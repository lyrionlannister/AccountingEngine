using System.Text.Json;
using Accounting.Ai;
using Accounting.Ai.Chat;
using Accounting.Ai.Proposals;
using Accounting.Ai.Tools;
using Accounting.Domain;
using Accounting.Domain.Ai;
using Accounting.Domain.Enums;
using Accounting.Domain.Notifications;
using Accounting.Notifications;
using Accounting.Services;
using Microsoft.Extensions.Options;

namespace Accounting.Tests;

/// <summary>
/// Escritura con aprobación humana (pieza 4) con proveedor falso y servicios
/// reales sobre repositorios falsos: la propuesta no crea nada hasta
/// aprobar, editar y aprobar crea borrador/tercero/recordatorio, rechazar no
/// crea, doble aprobación idempotente, otra empresa/usuario 404, Viewer
/// denegado, recordatorio con fecha ambigua o pasada pide confirmación,
/// vencimiento y auditoría de quién propuso/aprobó/resultado. El SQL/RLS y
/// el reclamo atómico contra Postgres no se prueban aquí.
/// </summary>
public class AgentWriteProposalServiceTests
{
    private sealed class MutableTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    // 2026-12-28 15:00 UTC = 10:00 en Bogotá.
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 15, 0, 0, TimeSpan.Zero);

    private sealed class FakeProposalRepository : IAgentWriteProposalRepository
    {
        public List<AgentWriteProposal> Items { get; } = [];
        private long _nextId = 1;

        public Task AddAsync(AgentWriteProposal proposal, CancellationToken ct)
        {
            Items.Add(proposal.WithIds(_nextId++));
            return Task.CompletedTask;
        }

        public Task<AgentWriteProposal?> FindAsync(long companyId, long userId, Guid publicId, CancellationToken ct) =>
            Task.FromResult(Items.FirstOrDefault(
                p => p.CompanyId == companyId && p.UserId == userId && p.PublicId == publicId));

        public Task<IReadOnlyList<AgentWriteProposal>> ListByConversationAsync(
            long companyId, long userId, long conversationId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<AgentWriteProposal>>(Items
                .Where(p => p.CompanyId == companyId && p.UserId == userId && p.ConversationId == conversationId)
                .OrderBy(p => p.Id).ToList());

        public Task<IReadOnlyList<AgentWriteProposal>> ListBySourceMessageAsync(
            long companyId, long userId, long sourceMessageId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<AgentWriteProposal>>(Items
                .Where(p => p.CompanyId == companyId && p.UserId == userId && p.SourceMessageId == sourceMessageId)
                .OrderBy(p => p.Id).ToList());

        public Task<IReadOnlyList<AgentWriteProposal>> ListPendingAsync(
            long companyId, long userId, int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<AgentWriteProposal>>(Items
                .Where(p => p.CompanyId == companyId && p.UserId == userId
                    && p.Status == AgentWriteProposalStatus.Pending)
                .OrderBy(p => p.ExpiresAt).Take(take).ToList());

        public Task<bool> TryClaimAsync(
            long companyId, long userId, Guid publicId, DateTimeOffset now, DateTimeOffset staleBefore,
            CancellationToken ct)
        {
            var proposal = Items.FirstOrDefault(
                p => p.CompanyId == companyId && p.UserId == userId && p.PublicId == publicId);
            var claimable = proposal is not null
                && (proposal.Status == AgentWriteProposalStatus.Pending
                    || (proposal.Status == AgentWriteProposalStatus.Executing
                        && proposal.ClaimedAt < staleBefore));
            if (!claimable)
                return Task.FromResult(false);
            proposal!.MarkExecuting(now);
            return Task.FromResult(true);
        }

        public Task SaveAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeReminders : IReminderRepository
    {
        public List<Reminder> Items { get; } = [];
        private long _nextId = 1;

        public Task AddAsync(Reminder reminder, CancellationToken ct)
        {
            Items.Add(reminder.WithIds(_nextId++));
            return Task.CompletedTask;
        }

        public Task<Reminder?> FindVisibleAsync(long companyId, long userId, Guid publicId, CancellationToken ct) =>
            Task.FromResult(Items.FirstOrDefault(
                r => r.CompanyId == companyId && r.PublicId == publicId && r.VisibleTo(userId)));

        public Task<IReadOnlyList<Reminder>> ListVisibleAsync(long companyId, long userId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Reminder>>(
                Items.Where(r => r.CompanyId == companyId && r.VisibleTo(userId)).ToList());

        public Task<bool> OccurrenceExistsAsync(long companyId, Guid seriesId, DateTimeOffset dueAtUtc, CancellationToken ct) =>
            Task.FromResult(Items.Any(r => r.CompanyId == companyId && r.SeriesId == seriesId && r.DueAtUtc == dueAtUtc));

        public Task SaveAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class ProposalAuditWriter : IAgentWriteProposalAuditWriter
    {
        public List<AgentWriteProposalAudit> Audits { get; } = [];
        public void Record(AgentWriteProposalAudit audit) => Audits.Add(audit);
    }

    private sealed class World
    {
        public MutableTimeProvider Time { get; } = new(Now);
        public FakeProposalRepository Proposals { get; } = new();
        public FakeJournalEntryRepository Entries { get; } = new();
        public FakePartyRepository Parties { get; } = new();
        public FakeReminders Reminders { get; } = new();
        public FakeAuditTrailWriter AuditTrail { get; } = new();
        public ProposalAuditWriter ProposalAudit { get; } = new();

        public Guid VoucherTypePublicId { get; }
        public Guid PeriodPublicId { get; }
        public Guid CashAccountPublicId { get; }
        public Guid IncomeAccountPublicId { get; }

        private readonly FakeAccountingPeriodRepository _periods = new();
        private readonly FakeVoucherTypeRepository _voucherTypes = new();
        private readonly FakeAccountRepository _accounts = new();
        private readonly FakeCostCenterRepository _costCenters = new();
        private readonly FakeCurrencyRepository _currencies = new();

        public World()
        {
            _currencies.Currencies.Add(Currency.Create("COP", "Peso colombiano", 2).WithIds(1));
            var period = AccountingPeriod.Create(1, "2026-12", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31))
                .WithIds(30);
            _periods.Periods.Add(period);
            PeriodPublicId = period.PublicId;
            var voucher = VoucherType.Create(1, "CE", "Comprobante de egreso", VoucherNumberingMode.Automatic)
                .WithIds(20);
            _voucherTypes.VoucherTypes.Add(voucher);
            VoucherTypePublicId = voucher.PublicId;
            var cash = Account.Create(1, "110505", "Caja general", AccountNature.Debit, AccountType.Asset, null, true)
                .WithIds(10);
            var income = Account.Create(1, "413595", "Ingresos", AccountNature.Credit, AccountType.Revenue, null, true)
                .WithIds(11);
            _accounts.Accounts.Add(cash);
            _accounts.Accounts.Add(income);
            CashAccountPublicId = cash.PublicId;
            IncomeAccountPublicId = income.PublicId;
        }

        public AgentWriteProposalService Service(
            string role = "Admin", long companyId = 1, long userId = 10, string country = "CO")
        {
            var context = new FakeCurrentCompanyContext(companyId, role, country, userId);
            var drafts = new JournalEntryDraftsService(
                Entries, _periods, _voucherTypes, _accounts, _costCenters, Parties, _currencies,
                AuditTrail, context);
            var parties = new PartiesService(Parties, AuditTrail, context);
            var reminders = new RemindersService(
                Reminders, [], context, Options.Create(new NotificationOptions()));
            var executor = new AgentWriteProposalExecutor(
                drafts, parties, reminders, _voucherTypes, _periods, _accounts, _costCenters,
                Parties, _currencies, context);
            return new AgentWriteProposalService(
                Proposals, executor, context, Options.Create(new AgentWriteProposalOptions()),
                Time, ProposalAudit);
        }

        public JsonElement DraftPayload(decimal amount = 500_000m, string description = "Venta de contado") =>
            Json($$"""
            {"tipoComprobanteId":"{{VoucherTypePublicId}}","periodoId":"{{PeriodPublicId}}",
             "fecha":"2026-12-28","descripcion":"{{description}}",
             "lineas":[
               {"cuentaId":"{{CashAccountPublicId}}","moneda":"COP","debito":{{amount}},"credito":0},
               {"cuentaId":"{{IncomeAccountPublicId}}","moneda":"COP","debito":0,"credito":{{amount}}}]}
            """);

        public static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();
    }

    [Fact]
    public async Task PropuestaBorrador_NoCreaNadaHastaAprobar_YAprobadoQuedaEnBorrador()
    {
        var world = new World();
        var service = world.Service(role: "Accountant");

        var card = await service.ProposeAsync(
            AgentWriteProposalKind.JournalEntryDraft, "crear_comprobante_borrador",
            world.DraftPayload(), conversationId: 7, sourceMessageId: 9, CancellationToken.None);

        Assert.Equal("pendiente", card.Status);
        Assert.Equal("comprobante_borrador", card.Kind);
        Assert.Contains("no se contabiliza", card.Summary);
        Assert.Empty(world.Entries.Entries);
        Assert.Empty(world.AuditTrail.Records);

        var approved = await service.ApproveAsync(card.PublicId, null, CancellationToken.None);

        Assert.Equal("aprobada", approved.Status);
        Assert.NotNull(approved.ResultPublicId);
        var entry = Assert.Single(world.Entries.Entries);
        Assert.Equal(JournalEntryStatus.Draft, entry.Status);
        Assert.Null(entry.SequenceNumber);
        Assert.Null(entry.PostedAt);
        Assert.Equal("agente-ia", entry.SourceModule);
        Assert.Equal(card.PublicId.ToString("N"), entry.SourceReference);
        var record = Assert.Single(world.AuditTrail.Records);
        Assert.Equal(AuditOperation.JournalEntryDraftCreated, record.Operation);
        Assert.StartsWith("agente-ia:usuario:10:propuesta:", record.Actor);
    }

    [Fact]
    public async Task EditarYAprobar_Tercero_CreaConElContenidoEditado()
    {
        var world = new World();
        var service = world.Service(role: "Admin");

        var card = await service.ProposeAsync(
            AgentWriteProposalKind.Party, "crear_tercero",
            World.Json("""{"codigo":"P-1","nombre":"Proveedor Uno"}"""),
            null, null, CancellationToken.None);
        Assert.Empty(world.Parties.Parties);

        var edited = await service.EditAsync(card.PublicId,
            World.Json("""{"codigo":"P-2","nombre":"Proveedor Dos S.A.S."}"""), CancellationToken.None);
        Assert.Equal("pendiente", edited.Status);
        Assert.Contains("P-2", edited.Summary);
        Assert.Empty(world.Parties.Parties);

        var approved = await service.ApproveAsync(card.PublicId, null, CancellationToken.None);

        Assert.Equal("aprobada", approved.Status);
        var party = Assert.Single(world.Parties.Parties);
        Assert.Equal("P-2", party.Code);
        Assert.Equal("Proveedor Dos S.A.S.", party.Name);
        Assert.Equal(party.PublicId, approved.ResultPublicId);
    }

    [Fact]
    public async Task AprobarConEdicion_Recordatorio_CreaConOrigenAgenteYHoraInterpretada()
    {
        var world = new World();
        var service = world.Service(role: "Accountant");

        var card = await service.ProposeAsync(
            AgentWriteProposalKind.Reminder, "programar_recordatorio",
            World.Json("""{"titulo":"Pagar nómina","fechaHoraLocal":"2026-12-28T16:00"}"""),
            null, null, CancellationToken.None);
        Assert.Contains("America/Bogota", card.Summary);
        Assert.Contains("4:00", card.Summary);
        Assert.Empty(world.Reminders.Items);

        var approved = await service.ApproveAsync(card.PublicId,
            World.Json("""{"titulo":"Pagar nómina y seguridad social","fechaHoraLocal":"2026-12-28T17:30","recurrencia":"mensual"}"""),
            CancellationToken.None);

        Assert.Equal("aprobada", approved.Status);
        var reminder = Assert.Single(world.Reminders.Items);
        Assert.Equal("Pagar nómina y seguridad social", reminder.Title);
        Assert.Equal(ReminderSource.Agent, reminder.Source);
        Assert.Equal(ReminderRecurrence.Monthly, reminder.Recurrence);
        // 17:30 en Bogotá = 22:30 UTC.
        Assert.Equal(new DateTimeOffset(2026, 12, 28, 22, 30, 0, TimeSpan.Zero), reminder.DueAtUtc);
        Assert.Equal(10, reminder.OwnerUserId);
    }

    [Fact]
    public async Task Rechazar_NoCreaNada_YNoSePuedeAprobarDespues()
    {
        var world = new World();
        var service = world.Service(role: "Admin");
        var card = await service.ProposeAsync(
            AgentWriteProposalKind.Party, "crear_tercero",
            World.Json("""{"codigo":"P-9","nombre":"No crear"}"""), null, null, CancellationToken.None);

        var rejected = await service.RejectAsync(card.PublicId, CancellationToken.None);
        var rejectedAgain = await service.RejectAsync(card.PublicId, CancellationToken.None);

        Assert.Equal("rechazada", rejected.Status);
        Assert.Equal("rechazada", rejectedAgain.Status);
        Assert.Empty(world.Parties.Parties);
        await Assert.ThrowsAsync<AgentWriteProposalConflictException>(
            () => service.ApproveAsync(card.PublicId, null, CancellationToken.None));
        Assert.Empty(world.Parties.Parties);
    }

    [Fact]
    public async Task DobleAprobacion_Idempotente_NoCreaDosVeces()
    {
        var world = new World();
        var service = world.Service(role: "Accountant");
        var draft = await service.ProposeAsync(
            AgentWriteProposalKind.JournalEntryDraft, "crear_comprobante_borrador",
            world.DraftPayload(), null, null, CancellationToken.None);
        var reminder = await service.ProposeAsync(
            AgentWriteProposalKind.Reminder, "programar_recordatorio",
            World.Json("""{"titulo":"Cerrar el mes","fechaHoraLocal":"2026-12-29T09:00"}"""),
            null, null, CancellationToken.None);

        var firstDraft = await service.ApproveAsync(draft.PublicId, null, CancellationToken.None);
        var secondDraft = await service.ApproveAsync(draft.PublicId, null, CancellationToken.None);
        var firstReminder = await service.ApproveAsync(reminder.PublicId, null, CancellationToken.None);
        var secondReminder = await service.ApproveAsync(reminder.PublicId, null, CancellationToken.None);

        Assert.Equal(firstDraft.ResultPublicId, secondDraft.ResultPublicId);
        Assert.Equal(firstReminder.ResultPublicId, secondReminder.ResultPublicId);
        Assert.Single(world.Entries.Entries);
        Assert.Single(world.Reminders.Items);
    }

    [Fact]
    public async Task OtraEmpresaUOtroUsuario_NoEncontradaYNadaSeCrea()
    {
        var world = new World();
        var owner = world.Service(role: "Admin", companyId: 1, userId: 10);
        var card = await owner.ProposeAsync(
            AgentWriteProposalKind.Party, "crear_tercero",
            World.Json("""{"codigo":"P-3","nombre":"Ajeno"}"""), null, null, CancellationToken.None);

        foreach (var intruder in new[]
                 {
                     world.Service(role: "Admin", companyId: 2, userId: 10),
                     world.Service(role: "Admin", companyId: 1, userId: 99)
                 })
        {
            await Assert.ThrowsAsync<AgentWriteProposalNotFoundException>(
                () => intruder.GetAsync(card.PublicId, CancellationToken.None));
            await Assert.ThrowsAsync<AgentWriteProposalNotFoundException>(
                () => intruder.ApproveAsync(card.PublicId, null, CancellationToken.None));
            await Assert.ThrowsAsync<AgentWriteProposalNotFoundException>(
                () => intruder.RejectAsync(card.PublicId, CancellationToken.None));
            await Assert.ThrowsAsync<AgentWriteProposalNotFoundException>(
                () => intruder.EditAsync(card.PublicId,
                    World.Json("""{"codigo":"X","nombre":"X"}"""), CancellationToken.None));
            Assert.Empty(await intruder.ListPendingAsync(CancellationToken.None));
        }
        Assert.Empty(world.Parties.Parties);
        Assert.Equal("pendiente", (await owner.GetAsync(card.PublicId, CancellationToken.None)).Status);
    }

    [Fact]
    public async Task Viewer_NoProponeNiAprueba_AccountantNoProponeTercero()
    {
        var world = new World();
        var viewer = world.Service(role: "Viewer");

        await Assert.ThrowsAsync<InsufficientRoleException>(() => viewer.ProposeAsync(
            AgentWriteProposalKind.JournalEntryDraft, "crear_comprobante_borrador",
            world.DraftPayload(), null, null, CancellationToken.None));
        await Assert.ThrowsAsync<InsufficientRoleException>(() => viewer.ProposeAsync(
            AgentWriteProposalKind.Reminder, "programar_recordatorio",
            World.Json("""{"titulo":"X","fechaHoraLocal":"2026-12-29T09:00"}"""),
            null, null, CancellationToken.None));
        Assert.Empty(world.Proposals.Items);

        var accountant = world.Service(role: "Accountant");
        await Assert.ThrowsAsync<InsufficientRoleException>(() => accountant.ProposeAsync(
            AgentWriteProposalKind.Party, "crear_tercero",
            World.Json("""{"codigo":"P-4","nombre":"Solo admin"}"""), null, null, CancellationToken.None));

        var card = await accountant.ProposeAsync(
            AgentWriteProposalKind.Reminder, "programar_recordatorio",
            World.Json("""{"titulo":"Revisar","fechaHoraLocal":"2026-12-29T09:00"}"""),
            null, null, CancellationToken.None);
        await Assert.ThrowsAsync<InsufficientRoleException>(
            () => viewer.ApproveAsync(card.PublicId, null, CancellationToken.None));
        Assert.Empty(world.Reminders.Items);
    }

    [Fact]
    public async Task Recordatorio_FechaAmbiguaOPasada_SeRechazaConLaInterpretacion()
    {
        var world = new World();
        var service = world.Service(role: "Accountant");

        // Sin fecha («a las 4») no pasa: hay que resolver el día y confirmarlo.
        var ambiguous = await Assert.ThrowsAsync<AgentWriteProposalValidationException>(
            () => service.ProposeAsync(
                AgentWriteProposalKind.Reminder, "programar_recordatorio",
                World.Json("""{"titulo":"Pagar nómina","fechaHoraLocal":"16:00"}"""),
                null, null, CancellationToken.None));
        Assert.Contains("ambigua", ambiguous.Message);

        // Hoy 9:00 en Bogotá ya pasó (son las 10:00): no se programa en silencio.
        var past = await Assert.ThrowsAsync<AgentWriteProposalValidationException>(
            () => service.ProposeAsync(
                AgentWriteProposalKind.Reminder, "programar_recordatorio",
                World.Json("""{"titulo":"Pagar nómina","fechaHoraLocal":"2026-12-28T09:00"}"""),
                null, null, CancellationToken.None));
        Assert.Contains("ya pasó", past.Message);
        Assert.Contains("America/Bogota", past.Message);
        Assert.Empty(world.Proposals.Items);
        Assert.Empty(world.Reminders.Items);

        // La interpretación válida queda en palabras en la tarjeta para confirmar.
        var card = await service.ProposeAsync(
            AgentWriteProposalKind.Reminder, "programar_recordatorio",
            World.Json("""{"titulo":"Pagar nómina","fechaHoraLocal":"2026-12-29T16:00"}"""),
            null, null, CancellationToken.None);
        Assert.Contains("29 de diciembre de 2026", card.Summary);
        Assert.Contains("4:00", card.Summary);
        Assert.Contains("Revisa la fecha y hora interpretadas", card.Summary);
    }

    [Fact]
    public async Task PropuestaVencida_NoSePuedeAprobarNiEditar()
    {
        var world = new World();
        var service = world.Service(role: "Admin");
        var card = await service.ProposeAsync(
            AgentWriteProposalKind.Party, "crear_tercero",
            World.Json("""{"codigo":"P-5","nombre":"Vence"}"""), null, null, CancellationToken.None);

        world.Time.Now = Now.AddHours(73);

        await Assert.ThrowsAsync<AgentWriteProposalConflictException>(
            () => service.ApproveAsync(card.PublicId, null, CancellationToken.None));
        Assert.Equal("vencida", (await service.GetAsync(card.PublicId, CancellationToken.None)).Status);
        Assert.Empty(await service.ListPendingAsync(CancellationToken.None));
        Assert.Empty(world.Parties.Parties);
        Assert.Contains(world.ProposalAudit.Audits,
            a => a.Outcome == AgentWriteProposalAuditOutcome.Expired);
    }

    [Fact]
    public async Task FalloAlAprobar_QuedaPendienteConMotivo_EditarYReintentarCrea()
    {
        var world = new World();
        var service = world.Service(role: "Admin");
        var card = await service.ProposeAsync(
            AgentWriteProposalKind.Party, "crear_tercero",
            World.Json("""{"codigo":"P-6","nombre":"Duplicado después"}"""),
            null, null, CancellationToken.None);

        // Alguien crea el código a mano entre la propuesta y la aprobación.
        world.Parties.Parties.Add(Party.Create(1, "P-6", "Creado en pantalla").WithIds(50));

        var error = await Assert.ThrowsAsync<AgentWriteProposalExecutionException>(
            () => service.ApproveAsync(card.PublicId, null, CancellationToken.None));
        Assert.Contains("P-6", error.Message);
        var pending = await service.GetAsync(card.PublicId, CancellationToken.None);
        Assert.Equal("pendiente", pending.Status);
        Assert.NotNull(pending.Error);
        Assert.Single(world.Parties.Parties);

        var approved = await service.ApproveAsync(card.PublicId,
            World.Json("""{"codigo":"P-7","nombre":"Duplicado después"}"""), CancellationToken.None);
        Assert.Equal("aprobada", approved.Status);
        Assert.Equal(2, world.Parties.Parties.Count);
        Assert.Contains(world.ProposalAudit.Audits,
            a => a.Outcome == AgentWriteProposalAuditOutcome.ExecutionFailed);
    }

    [Fact]
    public async Task Auditoria_QuienPropusoQuienAproboYResultado()
    {
        var world = new World();
        var service = world.Service(role: "Admin", userId: 10);
        var card = await service.ProposeAsync(
            AgentWriteProposalKind.Party, "crear_tercero",
            World.Json("""{"codigo":"P-8","nombre":"Auditado"}"""), null, null, CancellationToken.None);
        await service.EditAsync(card.PublicId,
            World.Json("""{"codigo":"P-8","nombre":"Auditado S.A.S."}"""), CancellationToken.None);
        var approved = await service.ApproveAsync(card.PublicId, null, CancellationToken.None);

        Assert.Equal(
            [AgentWriteProposalAuditOutcome.Proposed,
             AgentWriteProposalAuditOutcome.Edited,
             AgentWriteProposalAuditOutcome.Approved],
            world.ProposalAudit.Audits.Select(a => a.Outcome).ToArray());
        Assert.All(world.ProposalAudit.Audits, a =>
        {
            Assert.Equal(1, a.CompanyId);
            Assert.Equal(10, a.ProposedByUserId);
            Assert.Equal(card.PublicId, a.ProposalPublicId);
            Assert.Equal("crear_tercero", a.ToolName);
        });
        var approval = world.ProposalAudit.Audits[^1];
        Assert.Equal(10, approval.ResolvedByUserId);
        Assert.Equal(approved.ResultPublicId, approval.ResultPublicId);
    }

    [Fact]
    public async Task ReferenciaInventadaOCampoProhibido_SeRechazaAlProponer()
    {
        var world = new World();
        var service = world.Service(role: "Accountant");

        var invented = World.Json($$"""
            {"tipoComprobanteId":"{{world.VoucherTypePublicId}}","periodoId":"{{world.PeriodPublicId}}",
             "fecha":"2026-12-28","descripcion":"Cuenta inventada",
             "lineas":[{"cuentaId":"{{Guid.NewGuid()}}","debito":100,"credito":0}]}
            """);
        var error = await Assert.ThrowsAsync<AgentWriteProposalValidationException>(
            () => service.ProposeAsync(
                AgentWriteProposalKind.JournalEntryDraft, "crear_comprobante_borrador",
                invented, null, null, CancellationToken.None));
        Assert.Contains("no existe en la empresa activa", error.Message);

        // Ni el modelo ni la API pueden colar «contabilizar» en la tarjeta.
        var withPost = World.Json($$"""
            {"tipoComprobanteId":"{{world.VoucherTypePublicId}}","periodoId":"{{world.PeriodPublicId}}",
             "fecha":"2026-12-28","descripcion":"Con trampa","contabilizar":true,
             "lineas":[{"cuentaId":"{{world.CashAccountPublicId}}","debito":100,"credito":0}]}
            """);
        await Assert.ThrowsAsync<AgentWriteProposalValidationException>(
            () => service.ProposeAsync(
                AgentWriteProposalKind.JournalEntryDraft, "crear_comprobante_borrador",
                withPost, null, null, CancellationToken.None));
        Assert.Empty(world.Proposals.Items);
        Assert.Empty(world.Entries.Entries);
    }

    [Fact]
    public async Task ReclamoEnCurso_BloqueaSegundaAprobacion_YReclamoAbandonadoSeRecupera()
    {
        var world = new World();
        var service = world.Service(role: "Accountant");
        var card = await service.ProposeAsync(
            AgentWriteProposalKind.JournalEntryDraft, "crear_comprobante_borrador",
            world.DraftPayload(), null, null, CancellationToken.None);

        // Otra aprobación simultánea ya reclamó la tarjeta.
        var claimed = await world.Proposals.TryClaimAsync(
            1, 10, card.PublicId, Now, Now.AddMinutes(-10), CancellationToken.None);
        Assert.True(claimed);
        await Assert.ThrowsAsync<AgentWriteProposalConflictException>(
            () => service.ApproveAsync(card.PublicId, null, CancellationToken.None));
        Assert.Empty(world.Entries.Entries);

        // Pasada la ventana, el reclamo abandonado se recupera y aprueba una sola vez.
        world.Time.Now = Now.AddMinutes(11);
        var approved = await service.ApproveAsync(card.PublicId, null, CancellationToken.None);
        Assert.Equal("aprobada", approved.Status);
        Assert.Single(world.Entries.Entries);
    }

    private sealed class FakeChatRepository : IAgentChatRepository
    {
        public List<AgentConversation> Conversations { get; } = [];
        public List<AgentMessage> Messages { get; } = [];
        public List<AgentUsageEntry> Usage { get; } = [];
        private long _nextId = 1;

        public Task<AgentConversation?> FindConversationAsync(long companyId, long userId, Guid publicId, CancellationToken ct) =>
            Task.FromResult(Conversations.FirstOrDefault(
                c => c.CompanyId == companyId && c.UserId == userId && c.PublicId == publicId));
        public Task<AgentConversation?> FindConversationByIdAsync(long companyId, long userId, long conversationId, CancellationToken ct) =>
            Task.FromResult(Conversations.FirstOrDefault(
                c => c.CompanyId == companyId && c.UserId == userId && c.Id == conversationId));
        public Task<IReadOnlyList<AgentConversation>> ListConversationsAsync(long companyId, long userId, int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<AgentConversation>>(Conversations
                .Where(c => c.CompanyId == companyId && c.UserId == userId).Take(take).ToList());
        public Task AddConversationAsync(AgentConversation conversation, CancellationToken ct)
        {
            Conversations.Add(conversation.WithIds(_nextId++));
            return Task.CompletedTask;
        }
        public Task<IReadOnlyList<AgentMessage>> ListMessagesAsync(long conversationId, int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<AgentMessage>>(
                Messages.Where(m => m.ConversationId == conversationId).OrderBy(m => m.Id).ToList());
        public Task<IReadOnlyList<AgentMessage>> ListHistoryAsync(long conversationId, int take, long? beforeMessageId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<AgentMessage>>(Messages
                .Where(m => m.ConversationId == conversationId && !string.IsNullOrEmpty(m.Content)
                    && (beforeMessageId is null || m.Id < beforeMessageId))
                .OrderBy(m => m.Id).TakeLast(take).ToList());
        public Task AddMessageAsync(AgentMessage message, CancellationToken ct)
        {
            Messages.Add(message.WithIds(_nextId++));
            return Task.CompletedTask;
        }
        public async Task AddMessagesAsync(IReadOnlyList<AgentMessage> messages, CancellationToken ct)
        {
            foreach (var message in messages) await AddMessageAsync(message, ct);
        }
        public Task<AgentMessage?> FindUserMessageByIdempotencyKeyAsync(long companyId, long userId, string key, CancellationToken ct) =>
            Task.FromResult(Messages.FirstOrDefault(m => m.CompanyId == companyId && m.UserId == userId
                && m.Role == AgentMessageRole.User && m.IdempotencyKey == key));
        public Task<AgentMessage?> FindReplyAsync(long userMessageId, CancellationToken ct) =>
            Task.FromResult(Messages.FirstOrDefault(
                m => m.Role == AgentMessageRole.Assistant && m.ReplyToMessageId == userMessageId));
        public Task<bool> TryReserveUsageAsync(AgentUsageEntry entry, long monthlyLimit, long conversationLimit,
            DateTimeOffset monthStartUtc, DateTimeOffset monthEndUtc, DateTimeOffset now,
            TimeSpan reservationWindow, CancellationToken ct)
        {
            Usage.Add(entry.WithIds(_nextId++));
            return Task.FromResult(true);
        }
        public Task SaveUsageAsync(CancellationToken ct) => Task.CompletedTask;
        public Task<AgentUsageTotals> GetMonthlyUsageAsync(long companyId, DateTimeOffset monthStartUtc,
            DateTimeOffset monthEndUtc, DateTimeOffset now, TimeSpan reservationWindow, CancellationToken ct) =>
            Task.FromResult(new AgentUsageTotals(0, 0, 0));
        public Task SaveAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class TurnAuditWriter : IAgentChatAuditWriter
    {
        public void Record(AgentChatTurnAudit audit) { }
    }

    private sealed class ToolAuditWriter : IAgentToolCallAuditWriter
    {
        public List<AgentToolCallAudit> Audits { get; } = [];
        public void Record(AgentToolCallAudit audit) => Audits.Add(audit);
    }

    [Fact]
    public async Task LoopChat_ProveedorFalso_ProponeTarjetaEnLaRespuestaYSinCrear()
    {
        var world = new World();
        var proposals = world.Service(role: "Accountant");
        var provider = new FakeLlmProvider();
        provider.Enqueue(new LlmCompletion(
            "fake", "fake-model", null,
            [new LlmToolCall("call-1", "programar_recordatorio",
                """{"titulo":"Pagar nómina","fechaHoraLocal":"2026-12-28T16:00"}""")],
            LlmStopReason.ToolUse, new LlmUsage(100, 20)));
        provider.Enqueue(new LlmCompletion(
            "fake", "fake-model",
            "Te propongo el recordatorio para hoy a las 4:00 p. m.; apruébalo en la tarjeta.",
            [], LlmStopReason.EndTurn, new LlmUsage(100, 30)));

        var context = new FakeCurrentCompanyContext(1, "Accountant", "CO", 10);
        var registry = new AgentToolRegistry([], [new ProgramarRecordatorioTool(proposals)]);
        var toolAudit = new ToolAuditWriter();
        var executor = new AgentToolExecutor(registry, context, toolAudit, world.Time);
        var chat = new AgentChatService(
            new FakeChatRepository(),
            new LlmProviderRegistry([provider], Options.Create(new LlmOptions { Provider = "fake" })),
            registry, executor, context, Options.Create(new AgentChatOptions()),
            world.Time, new TurnAuditWriter(), proposals);

        var turn = await chat.SendAsync(null,
            new AgentChatSendInput("Recuérdame pagar nómina a las 4"), CancellationToken.None);

        Assert.Equal(AgentTurnOutcome.Completed, turn.Outcome);
        var card = Assert.Single(turn.Proposals);
        Assert.Equal("pendiente", card.Status);
        Assert.Equal("recordatorio", card.Kind);
        Assert.Equal(turn.ConversationPublicId, card.ConversationPublicId);
        Assert.Empty(world.Reminders.Items);
        Assert.Equal(AgentToolCallOutcome.Proposed, Assert.Single(toolAudit.Audits).Outcome);
        // Al modelo se le ofreció la herramienta de escritura por su rol.
        Assert.Contains(provider.Requests[0].Tools ?? [],
            t => t.Name == "programar_recordatorio");

        // Y la tarjeta del turno se aprueba por la misma vía de la API.
        var approved = await proposals.ApproveAsync(card.PublicId, null, CancellationToken.None);
        Assert.Equal("aprobada", approved.Status);
        Assert.Single(world.Reminders.Items);
    }
}
