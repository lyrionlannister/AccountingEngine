using System.Globalization;
using System.Text.Json;
using Accounting.Domain.Ai;
using Accounting.Domain.Notifications;
using Accounting.DTOs;
using Accounting.Notifications;
using Accounting.Services;
using Shared;

namespace Accounting.Ai.Proposals;

/// <summary>
/// Ejecuta una tarjeta ya aprobada llamando a los servicios existentes (nunca
/// a controladores ni escribiendo directo en repositorios de dominio): el
/// borrador pasa por <see cref="JournalEntryDraftsService"/> y nace en
/// borrador sin contabilizar, el tercero por <see cref="PartiesService"/> y
/// el recordatorio por <see cref="RemindersService"/> con origen agente. Las
/// validaciones normales de cada servicio (rol, periodo abierto, moneda
/// base, código único) son la autoridad al aprobar, aunque la tarjeta se
/// haya propuesto hace horas.
///
/// Los ids públicos de la tarjeta se resuelven a ids internos dentro de la
/// empresa activa, igual que hace el controlador de comprobantes: una
/// referencia de otra empresa responde no encontrada. La misma resolución se
/// usa al proponer/editar para que la tarjeta no nazca con referencias
/// inventadas.
/// </summary>
public interface IAgentWriteProposalExecutor
{
    /// <summary>Comprueba que las referencias del payload existen en la empresa (sin crear nada).</summary>
    Task ValidateReferencesAsync(AgentWriteProposalKind kind, string payloadJson, CancellationToken ct);

    /// <summary>Crea el registro aprobado y devuelve su id público.</summary>
    Task<Guid> ExecuteAsync(AgentWriteProposal proposal, CancellationToken ct);
}

public sealed class AgentWriteProposalExecutor(
    JournalEntryDraftsService journalEntryDrafts,
    PartiesService parties,
    RemindersService reminders,
    IVoucherTypeRepository voucherTypes,
    IAccountingPeriodRepository periods,
    IAccountRepository accounts,
    ICostCenterRepository costCenters,
    IPartyRepository partyRepository,
    ICurrencyRepository currencies,
    ICurrentCompanyContext currentCompany) : IAgentWriteProposalExecutor
{
    /// <summary>Origen del borrador creado por el agente; la referencia es la tarjeta (idempotencia).</summary>
    public const string DraftSourceModule = "agente-ia";

    public async Task ValidateReferencesAsync(AgentWriteProposalKind kind, string payloadJson, CancellationToken ct)
    {
        switch (kind)
        {
            case AgentWriteProposalKind.JournalEntryDraft:
                await ResolveDraftAsync(ParseDraft(payloadJson), ct);
                break;
            case AgentWriteProposalKind.Party:
                var party = ParseParty(payloadJson);
                var existing = await parties.SearchAsync(
                    currentCompany.CompanyId, party.Code, isActive: null, page: 1, pageSize: 50, ct);
                if (existing.Items.Any(p => string.Equals(p.Code, party.Code, StringComparison.OrdinalIgnoreCase)))
                    throw new AgentWriteProposalValidationException(
                        $"Ya existe un tercero con el código '{party.Code}' en esta empresa. " +
                        "Usa otro código o busca el tercero existente.");
                break;
            case AgentWriteProposalKind.Reminder:
                // Sin referencias: la fecha interpretada ya se validó en el payload.
                break;
        }
    }

    public async Task<Guid> ExecuteAsync(AgentWriteProposal proposal, CancellationToken ct)
    {
        var actor = ActorFor(proposal);
        return proposal.Kind switch
        {
            AgentWriteProposalKind.JournalEntryDraft => await ExecuteDraftAsync(proposal, actor, ct),
            AgentWriteProposalKind.Party => await ExecutePartyAsync(proposal, actor, ct),
            AgentWriteProposalKind.Reminder => await ExecuteReminderAsync(proposal, ct),
            _ => throw new AgentWriteProposalValidationException("Ese tipo de propuesta no existe.")
        };
    }

    /// <summary>
    /// Actor de auditoría del registro creado: deja claro que nació del agente
    /// con aprobación de ese usuario y desde qué tarjeta (cabe en los 100
    /// caracteres de la columna de auditoría).
    /// </summary>
    private string ActorFor(AgentWriteProposal proposal) =>
        $"agente-ia:usuario:{currentCompany.UserId}:propuesta:{proposal.PublicId:N}";

    private async Task<Guid> ExecuteDraftAsync(AgentWriteProposal proposal, string actor, CancellationToken ct)
    {
        var payload = ParseDraft(proposal.PayloadJson);
        var resolved = await ResolveDraftAsync(payload, ct);
        var request = new SaveJournalEntryDraftRequest(
            currentCompany.CompanyId,
            resolved.VoucherTypeId,
            resolved.PeriodId,
            DateOnly.ParseExact(payload.EntryDate, "yyyy-MM-dd", CultureInfo.InvariantCulture),
            payload.Description,
            actor,
            resolved.Lines,
            SourceModule: DraftSourceModule,
            // Idempotencia del servicio: si el proceso cae tras crear el
            // borrador y la tarjeta se reclama de nuevo, reintentar devuelve
            // el mismo borrador en vez de crear otro.
            SourceReference: proposal.PublicId.ToString("N"));
        var result = await journalEntryDrafts.CreateAsync(request, ct);
        return result.PublicId;
    }

    private async Task<Guid> ExecutePartyAsync(AgentWriteProposal proposal, string actor, CancellationToken ct)
    {
        var payload = ParseParty(proposal.PayloadJson);
        var created = await parties.CreateAsync(
            currentCompany.CompanyId,
            new CreateMasterDataRequest(payload.Code, payload.Name, actor), ct);
        return created.PublicId;
    }

    private async Task<Guid> ExecuteReminderAsync(AgentWriteProposal proposal, CancellationToken ct)
    {
        using var document = JsonDocument.Parse(proposal.PayloadJson);
        var payload = AgentWriteProposalPayloads.ParseReminder(document.RootElement, DateTimeOffset.MinValue);
        var created = await reminders.CreateAsync(
            new ReminderInput(
                payload.Title, payload.Detail, payload.DueAtUtc(), payload.TimeZoneId,
                payload.RecurrenceValue().ToString(), payload.Urgent, AssignedUserPublicId: null),
            ct, ReminderSource.Agent);
        return created.PublicId;
    }

    private sealed record ResolvedDraft(
        long VoucherTypeId, long PeriodId, IReadOnlyList<JournalEntryLineRequest> Lines);

    private async Task<ResolvedDraft> ResolveDraftAsync(JournalEntryDraftProposalPayload payload, CancellationToken ct)
    {
        var companyId = currentCompany.CompanyId;
        var voucherType = await voucherTypes.FindByPublicIdAsync(companyId, payload.VoucherTypePublicId, ct)
            ?? throw ReferenceNotFound("El tipo de comprobante");
        var period = await periods.FindByPublicIdAsync(companyId, payload.PeriodPublicId, ct)
            ?? throw ReferenceNotFound("El periodo contable");

        var accountIds = payload.Lines.Select(l => l.AccountPublicId).Distinct().ToList();
        var costCenterIds = payload.Lines.Where(l => l.CostCenterPublicId is not null)
            .Select(l => l.CostCenterPublicId!.Value).Distinct().ToList();
        var partyIds = payload.Lines.Where(l => l.PartyPublicId is not null)
            .Select(l => l.PartyPublicId!.Value).Distinct().ToList();
        var currencyCodes = payload.Lines.Select(l => l.CurrencyCode).Distinct().ToList();

        var accountsById = (await accounts.FindManyByPublicIdAsync(companyId, accountIds, ct))
            .ToDictionary(a => a.PublicId);
        var costCentersById = costCenterIds.Count == 0
            ? []
            : (await costCenters.FindManyByPublicIdAsync(companyId, costCenterIds, ct))
                .ToDictionary(c => c.PublicId);
        var partiesById = partyIds.Count == 0
            ? []
            : (await partyRepository.FindManyByPublicIdAsync(companyId, partyIds, ct))
                .ToDictionary(p => p.PublicId);
        var currenciesByCode = (await currencies.FindManyByCodeAsync(currencyCodes, ct))
            .ToDictionary(c => c.Code);

        var lines = new List<JournalEntryLineRequest>(payload.Lines.Count);
        foreach (var line in payload.Lines)
        {
            if (!accountsById.TryGetValue(line.AccountPublicId, out var account))
                throw ReferenceNotFound("Una cuenta de las líneas");
            long? costCenterId = null;
            if (line.CostCenterPublicId is { } costCenterPublicId)
            {
                if (!costCentersById.TryGetValue(costCenterPublicId, out var costCenter))
                    throw ReferenceNotFound("Un centro de costo de las líneas");
                costCenterId = costCenter.Id;
            }
            long? partyId = null;
            if (line.PartyPublicId is { } partyPublicId)
            {
                if (!partiesById.TryGetValue(partyPublicId, out var party))
                    throw ReferenceNotFound("Un tercero de las líneas");
                partyId = party.Id;
            }
            if (!currenciesByCode.TryGetValue(line.CurrencyCode, out var currency))
                throw new AgentWriteProposalValidationException(
                    $"La moneda '{line.CurrencyCode}' no existe en el catálogo. Colombia contabiliza en COP.");
            lines.Add(new JournalEntryLineRequest(
                account.Id, costCenterId, partyId, currency.Id,
                line.DebitAmount, line.CreditAmount, line.Description));
        }
        return new ResolvedDraft(voucherType.Id, period.Id, lines);
    }

    private static AgentWriteProposalValidationException ReferenceNotFound(string what) =>
        new($"{what} no existe en la empresa activa. Búscalo con las herramientas de lectura y usa su id público.");

    private static JournalEntryDraftProposalPayload ParseDraft(string payloadJson)
    {
        using var document = JsonDocument.Parse(payloadJson);
        return AgentWriteProposalPayloads.ParseJournalEntryDraft(document.RootElement);
    }

    private static PartyProposalPayload ParseParty(string payloadJson)
    {
        using var document = JsonDocument.Parse(payloadJson);
        return AgentWriteProposalPayloads.ParseParty(document.RootElement);
    }
}
