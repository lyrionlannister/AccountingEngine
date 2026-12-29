using System.Text.Json;
using Accounting.Ai.Tools;
using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Models;
using Accounting.Services;

namespace Accounting.Tests;

/// <summary>
/// Herramientas de lectura del agente sobre los servicios existentes con
/// repositorios falsos (mismo patrón del repo): cada herramienta devuelve
/// datos de la empresa activa con su pantalla fuente, lo de otra empresa no
/// se ve ni se confirma, y los límites se rechazan en español.
/// </summary>
public class AgentReadToolsTests
{
    internal sealed class Fixture
    {
        public FakeAccountBalanceSnapshotRepository Snapshots { get; } = new();
        public FakeAccountingPeriodRepository Periods { get; } = new();
        public FakeAccountRepository Accounts { get; } = new();
        public FakeAccountLedgerRepository Ledger { get; } = new();
        public FakeJournalEntryRepository Entries { get; } = new();
        public FakeVoucherTypeRepository VoucherTypes { get; } = new();
        public FakePartyRepository Parties { get; } = new();
        public FakeDashboardRepository Dashboard { get; } = new();
        public List<AgentToolCallAudit> Audits { get; } = [];

        private sealed class AuditWriter(List<AgentToolCallAudit> audits) : IAgentToolCallAuditWriter
        {
            public void Record(AgentToolCallAudit audit) => audits.Add(audit);
        }

        public AgentToolExecutor BuildExecutor(string role = "Viewer", long companyId = 1, long userId = 10)
        {
            var currentCompany = new FakeCurrentCompanyContext(companyId, role, "CO", userId);
            var auditTrail = new FakeAuditTrailWriter();
            var snapshotsQuery = new AccountBalanceSnapshotsQueryService(Snapshots, Periods, Accounts, currentCompany);
            var accountsService = new AccountsService(Accounts, auditTrail, currentCompany);
            var journalQuery = new JournalEntriesQueryService(
                Entries, Periods, VoucherTypes, Accounts,
                new FakeCostCenterRepository(), Parties, Currencies());
            IReadAgentTool[] tools =
            [
                new ConsultarSaldosTool(
                    snapshotsQuery, accountsService,
                    new AccountingPeriodsService(Periods, auditTrail, currentCompany)),
                new BalanceComprobacionTool(snapshotsQuery),
                new LibroMayorTool(new AccountLedgerQueryService(Ledger, Accounts, currentCompany)),
                new BuscarComprobantesTool(journalQuery),
                new DetalleComprobanteTool(journalQuery),
                new BuscarTercerosTool(new PartiesService(Parties, auditTrail, currentCompany)),
                new BuscarCuentasTool(accountsService),
                new ResumenPanelTool(new DashboardTodayQueryService(
                    Dashboard, currentCompany,
                    new FixedTimeProvider(new DateTimeOffset(2027, 2, 15, 15, 0, 0, TimeSpan.Zero))))
            ];
            return new AgentToolExecutor(
                new AgentToolRegistry(tools, []), currentCompany, new AuditWriter(Audits), TimeProvider.System);
        }

        private static FakeCurrencyRepository Currencies()
        {
            var currencies = new FakeCurrencyRepository();
            currencies.Currencies.Add(Currency.Create("COP", "Peso colombiano", 2).WithIds(1));
            return currencies;
        }

        private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
        {
            public override DateTimeOffset GetUtcNow() => now;
        }
    }

    private static readonly AgentToolContext Context = new(CompanyId: 1, UserId: 10);

    private static AccountingPeriod Period(long companyId = 1) =>
        AccountingPeriod.Create(companyId, "Febrero 2027", new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28)).WithIds(5);

    private static Account Cash(long companyId = 1) =>
        Account.Create(companyId, "110505", "Caja general", AccountNature.Debit, AccountType.Asset, null, true).WithIds(7);

    private static string Args(object value) => JsonSerializer.Serialize(value);

    private static JsonElement Data(AgentToolResult result)
    {
        Assert.True(result.IsSuccess, result.ErrorMessage);
        return result.Data!.Value;
    }

    [Fact]
    public async Task ConsultarSaldos_ReturnsOpeningPeriodAndNetInCopWithSourceScreen()
    {
        var fixture = new Fixture();
        var period = Period();
        var cash = Cash();
        fixture.Periods.Periods.Add(period);
        fixture.Accounts.Accounts.Add(cash);
        fixture.Snapshots.Snapshots.Add(AccountBalanceSnapshot.Create(
            1, 5, 7, currencyId: 1, debitTotal: 500_000m, creditTotal: 200_000m, DateTimeOffset.UtcNow));
        fixture.Snapshots.OpeningNets[7] = 1_000_000m;

        var result = await fixture.BuildExecutor().ExecuteAsync(
            Context, "consultar_saldos",
            Args(new { periodoPublicId = period.PublicId, cuentaPublicId = cash.PublicId }), CancellationToken.None);

        var data = Data(result);
        Assert.Equal("110505", data.GetProperty("cuenta").GetProperty("codigo").GetString());
        Assert.Equal(1_000_000m, data.GetProperty("saldoInicialDebito").GetDecimal());
        Assert.Equal(500_000m, data.GetProperty("debitosDelPeriodo").GetDecimal());
        Assert.Equal(1_300_000m, data.GetProperty("saldoNeto").GetDecimal());
        Assert.Equal("COP", data.GetProperty("moneda").GetString());
        Assert.Equal("/balanza", result.Source!.Route);
        Assert.Equal(AgentToolCallOutcome.Succeeded, fixture.Audits.Single().Outcome);
    }

    [Fact]
    public async Task ConsultarSaldos_AccountOfAnotherCompany_NotFoundWithoutLeaking()
    {
        var fixture = new Fixture();
        var period = Period();
        var foreignCash = Cash(companyId: 2);
        fixture.Periods.Periods.Add(period);
        fixture.Accounts.Accounts.Add(foreignCash);

        var result = await fixture.BuildExecutor().ExecuteAsync(
            Context, "consultar_saldos",
            Args(new { periodoPublicId = period.PublicId, cuentaPublicId = foreignCash.PublicId }), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(AgentToolErrorCodes.NotFound, result.ErrorCode);
        Assert.Null(result.Data);
        Assert.Equal(AgentToolCallOutcome.NotFound, fixture.Audits.Single().Outcome);
    }

    [Fact]
    public async Task BalanceComprobacion_ReturnsPageTotalsAndTruncation()
    {
        var fixture = new Fixture();
        var period = Period();
        fixture.Periods.Periods.Add(period);
        fixture.Snapshots.TrialBalanceItems =
        [
            new(Guid.NewGuid(), "110505", "Caja general", AccountNature.Debit, AccountType.Asset, 100m, 0m, 50m, 20m, null),
            new(Guid.NewGuid(), "220505", "Proveedores", AccountNature.Credit, AccountType.Liability, 0m, 80m, 10m, 40m, null)
        ];
        fixture.Snapshots.TrialBalanceTotals = new TrialBalanceTotals(100m, 80m, 60m, 60m);

        var result = await fixture.BuildExecutor().ExecuteAsync(
            Context, "balance_comprobacion",
            Args(new { periodoPublicId = period.PublicId, limite = 1 }), CancellationToken.None);

        var data = Data(result);
        Assert.Equal(2, data.GetProperty("totalCuentas").GetInt32());
        Assert.Equal(1, data.GetProperty("cuentas").GetArrayLength());
        Assert.Equal(130m, data.GetProperty("cuentas")[0].GetProperty("saldoNeto").GetDecimal());
        Assert.Equal("COP", data.GetProperty("totales").GetProperty("moneda").GetString());
        Assert.True(result.Truncated);
        Assert.Equal("/balanza", result.Source!.Route);
    }

    [Fact]
    public async Task LibroMayor_ReturnsMovementsWithRunningBalanceAndLink()
    {
        var fixture = new Fixture();
        var cash = Cash();
        fixture.Accounts.Accounts.Add(cash);
        fixture.Ledger.NextData = new AccountLedgerData(
            [new AccountLedgerMovement(Guid.NewGuid(), 1, new DateOnly(2027, 2, 10), 3, "CC",
                null, null, null, "Venta de contado", 100m, 0m)],
            TotalItems: 1, OpeningBalance: 1000m, BalanceBeforePage: 0m, DebitTotal: 100m, CreditTotal: 0m);

        var result = await fixture.BuildExecutor().ExecuteAsync(
            Context, "libro_mayor",
            Args(new { cuentaPublicId = cash.PublicId, desde = "2027-02-01", hasta = "2027-02-28" }),
            CancellationToken.None);

        var data = Data(result);
        Assert.Equal(1100m, data.GetProperty("movimientos")[0].GetProperty("saldoAcumulado").GetDecimal());
        Assert.Equal(1100m, data.GetProperty("totales").GetProperty("saldoFinal").GetDecimal());
        Assert.StartsWith("/polizas/", data.GetProperty("movimientos")[0].GetProperty("enlace").GetString());
        Assert.Equal($"/libro-mayor?account={cash.PublicId}", result.Source!.Route);
    }

    [Fact]
    public async Task LibroMayor_InvertedRange_InvalidArgumentsInSpanish()
    {
        var fixture = new Fixture();
        var cash = Cash();
        fixture.Accounts.Accounts.Add(cash);

        var result = await fixture.BuildExecutor().ExecuteAsync(
            Context, "libro_mayor",
            Args(new { cuentaPublicId = cash.PublicId, desde = "2027-03-01", hasta = "2027-02-01" }),
            CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(AgentToolErrorCodes.InvalidArguments, result.ErrorCode);
        Assert.Contains("fecha inicial", result.ErrorMessage);
    }

    private static Fixture WithEntries(out JournalEntry own, out JournalEntry foreign)
    {
        var fixture = new Fixture();
        fixture.Periods.Periods.Add(Period());
        fixture.VoucherTypes.VoucherTypes.Add(
            VoucherType.Create(1, "CC", "Comprobante de contabilidad", VoucherNumberingMode.Automatic).WithIds(3));
        fixture.Accounts.Accounts.Add(Cash());
        fixture.Accounts.Accounts.Add(
            Account.Create(1, "413505", "Ventas", AccountNature.Credit, AccountType.Revenue, null, true).WithIds(8));
        own = JournalEntry.Create(1, 3, 5, new DateOnly(2027, 2, 10), "Venta de contado").WithIds(21);
        own.AddLine(7, null, null, 1, 300_000m, 0m);
        own.AddLine(8, null, null, 1, 0m, 300_000m);
        own.AssignSequenceNumber(12);
        foreign = JournalEntry.Create(2, 3, 5, new DateOnly(2027, 2, 10), "Venta de otra empresa").WithIds(22);
        fixture.Entries.Entries.AddRange([own, foreign]);
        return fixture;
    }

    [Fact]
    public async Task BuscarComprobantes_OnlyOwnCompanyAndSpanishStatus()
    {
        var fixture = WithEntries(out _, out _);

        var result = await fixture.BuildExecutor().ExecuteAsync(
            Context, "buscar_comprobantes", Args(new { texto = "Venta", estado = "borrador" }), CancellationToken.None);

        var data = Data(result);
        Assert.Equal(1, data.GetProperty("totalComprobantes").GetInt32());
        var entry = data.GetProperty("comprobantes")[0];
        Assert.Equal("Venta de contado", entry.GetProperty("descripcion").GetString());
        Assert.Equal("borrador", entry.GetProperty("estado").GetString());
        Assert.Equal("/polizas", result.Source!.Route);
    }

    [Fact]
    public async Task DetalleComprobante_ReturnsLinesAndTotals_ForeignEntryNotFound()
    {
        var fixture = WithEntries(out var own, out var foreign);
        var executor = fixture.BuildExecutor();

        var result = await executor.ExecuteAsync(
            Context, "detalle_comprobante", Args(new { comprobantePublicId = own.PublicId }), CancellationToken.None);
        var data = Data(result);
        Assert.Equal(300_000m, data.GetProperty("totalDebitos").GetDecimal());
        Assert.Equal(300_000m, data.GetProperty("totalCreditos").GetDecimal());
        Assert.Equal(2, data.GetProperty("lineas").GetArrayLength());
        Assert.Equal("110505", data.GetProperty("lineas")[0].GetProperty("codigoCuenta").GetString());
        Assert.Equal($"/polizas/{own.PublicId}", result.Source!.Route);

        var foreignResult = await executor.ExecuteAsync(
            Context, "detalle_comprobante", Args(new { comprobantePublicId = foreign.PublicId }), CancellationToken.None);
        Assert.False(foreignResult.IsSuccess);
        Assert.Equal(AgentToolErrorCodes.NotFound, foreignResult.ErrorCode);
        Assert.Null(foreignResult.Data);
    }

    [Fact]
    public async Task BuscarTerceros_TextSearchIsCaseInsensitiveAndScopedToCompany()
    {
        var fixture = new Fixture();
        fixture.Parties.Parties.Add(Party.Create(1, "900123", "Distribuidora Andina").WithIds(1));
        fixture.Parties.Parties.Add(Party.Create(1, "800456", "Papelería Central").WithIds(2));
        fixture.Parties.Parties.Add(Party.Create(2, "900999", "Distribuidora de otra empresa").WithIds(3));

        var result = await fixture.BuildExecutor().ExecuteAsync(
            Context, "buscar_terceros", Args(new { texto = "distribuidora" }), CancellationToken.None);

        var data = Data(result);
        Assert.Equal(1, data.GetProperty("totalTerceros").GetInt32());
        Assert.Equal("Distribuidora Andina", data.GetProperty("terceros")[0].GetProperty("nombre").GetString());
        Assert.Equal("/maestros?tab=parties", result.Source!.Route);
    }

    [Fact]
    public async Task BuscarTerceros_PercentSignIsLiteralNotWildcard()
    {
        var fixture = new Fixture();
        fixture.Parties.Parties.Add(Party.Create(1, "900123", "Distribuidora Andina").WithIds(1));

        var result = await fixture.BuildExecutor().ExecuteAsync(
            Context, "buscar_terceros", Args(new { texto = "%" }), CancellationToken.None);

        Assert.Equal(0, Data(result).GetProperty("totalTerceros").GetInt32());
    }

    [Fact]
    public async Task BuscarCuentas_ByCodePrefixTextAndType()
    {
        var fixture = new Fixture();
        fixture.Accounts.Accounts.Add(Cash());
        fixture.Accounts.Accounts.Add(
            Account.Create(1, "111005", "Bancos", AccountNature.Debit, AccountType.Asset, null, true).WithIds(9));
        fixture.Accounts.Accounts.Add(
            Account.Create(2, "110505", "Caja de otra empresa", AccountNature.Debit, AccountType.Asset, null, true).WithIds(10));

        var result = await fixture.BuildExecutor().ExecuteAsync(
            Context, "buscar_cuentas", Args(new { texto = "1105", tipo = "activo" }), CancellationToken.None);

        var data = Data(result);
        Assert.Equal(1, data.GetProperty("totalCuentas").GetInt32());
        var account = data.GetProperty("cuentas")[0];
        Assert.Equal("deudora", account.GetProperty("naturaleza").GetString());
        Assert.True(account.GetProperty("admiteMovimientos").GetBoolean());
        Assert.Equal("/cuentas", result.Source!.Route);
    }

    [Fact]
    public async Task ResumenPanel_ReturnsHeroBalancesPeriodAndTasks()
    {
        var fixture = new Fixture();
        fixture.Dashboard.NextData = new DashboardData(
            OpenPeriods: [new DashboardPeriodRow(Guid.NewGuid(), "Febrero 2027", new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28))],
            BalancesByCode:
            [
                new("110505", AccountType.Asset, 300_000m),
                new("130505", AccountType.Asset, 850_000m),
                new("220505", AccountType.Liability, -640_000m)
            ],
            FlowByCodeMonth: [new(2027, 2, "413505", AccountType.Revenue, 0m, 2_000_000m)],
            DraftEntries: 2, RejectedInvoices: 0, DraftInvoices: 0, PendingReopenRequests: 0,
            OverdueReminders: 0, DueTodayReminders: 0, UnreadNotifications: 1,
            UpcomingReminders: [], Notices: []);

        var result = await fixture.BuildExecutor().ExecuteAsync(
            Context, "resumen_panel", "{}", CancellationToken.None);

        var data = Data(result);
        Assert.Equal("COP", data.GetProperty("moneda").GetString());
        Assert.Equal(300_000m, data.GetProperty("saldos").GetProperty("cajaYBancos").GetDecimal());
        Assert.Equal(640_000m, data.GetProperty("saldos").GetProperty("porPagar").GetDecimal());
        Assert.Equal("Febrero 2027", data.GetProperty("periodoActual").GetProperty("nombre").GetString());
        Assert.Equal("/panel", result.Source!.Route);
    }

    [Theory]
    [InlineData("buscar_terceros", """{"limite":51}""")]
    [InlineData("balance_comprobacion", """{"periodoPublicId":"11111111-1111-1111-1111-111111111111","limite":101}""")]
    [InlineData("buscar_comprobantes", """{"texto":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"}""")]
    [InlineData("resumen_panel", """{"empresa":2}""")]
    [InlineData("detalle_comprobante", """{"comprobantePublicId":21}""")]
    [InlineData("buscar_cuentas", """{"tipo":"otro"}""")]
    public async Task LimitsAndWhitelist_AreRejectedInSpanish(string tool, string arguments)
    {
        var fixture = new Fixture();

        var result = await fixture.BuildExecutor().ExecuteAsync(Context, tool, arguments, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(AgentToolErrorCodes.InvalidArguments, result.ErrorCode);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }
}
