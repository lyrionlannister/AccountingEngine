using Accounting.Domain.Enums;
using Accounting.Models;
using Accounting.Services;

namespace Accounting.Tests;

public class DashboardTodayQueryServiceTests
{
    // 2027-02-15 15:00 UTC = 10:00 en Bogotá: hoy es 2027-02-15 y el mes en curso, febrero de 2027.
    private static readonly DateTimeOffset NowUtc = new(2027, 2, 15, 15, 0, 0, TimeSpan.Zero);

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static (DashboardTodayQueryService Service, FakeDashboardRepository Dashboard) Build(
        string role = "Viewer", string countryCode = "CO", DateTimeOffset? now = null)
    {
        var dashboard = new FakeDashboardRepository();
        var service = new DashboardTodayQueryService(
            dashboard,
            new FakeCurrentCompanyContext(companyId: 1, role: role, countryCode: countryCode, userId: 10),
            new FixedTimeProvider(now ?? NowUtc));
        return (service, dashboard);
    }

    private static DashboardPeriodRow Period(string name, string start, string end) => new(
        Guid.NewGuid(), name, DateOnly.Parse(start), DateOnly.Parse(end));

    [Fact]
    public async Task GetAsync_Colombia_HeroBalancesClassifyByPucGroupAndClass()
    {
        var (service, dashboard) = Build();
        dashboard.NextData = new DashboardData(
            OpenPeriods: [Period("Febrero 2027", "2027-02-01", "2027-02-28")],
            BalancesByCode:
            [
                new("110505", AccountType.Asset, 300_000m),      // caja
                new("111005", AccountType.Asset, 1_200_000m),    // bancos
                new("130505", AccountType.Asset, 850_000m),      // clientes
                new("135515", AccountType.Asset, 50_000m),       // anticipo de impuestos: sigue siendo deudor (13)
                new("143505", AccountType.Asset, 999_000m),      // inventarios: no es héroe
                new("220505", AccountType.Liability, -640_000m), // proveedores
                new("233595", AccountType.Liability, -60_000m),  // cuentas por pagar
                new("240805", AccountType.Liability, -120_000m), // IVA por pagar: fuera del héroe a propósito
                new("413505", AccountType.Revenue, -2_000_000m),
                new("510506", AccountType.Expense, 700_000m)
            ],
            FlowByCodeMonth:
            [
                new(2027, 2, "413505", AccountType.Revenue, 100_000m, 2_000_000m),
                new(2027, 2, "510506", AccountType.Expense, 700_000m, 0m),
                new(2027, 2, "613505", AccountType.Expense, 450_000m, 0m)
            ],
            DraftEntries: 0, RejectedInvoices: 0, DraftInvoices: 0, PendingReopenRequests: 0,
            OverdueReminders: 0, DueTodayReminders: 0, UnreadNotifications: 0,
            UpcomingReminders: [], Notices: []);

        var result = await service.GetAsync(companyId: 1, CancellationToken.None);

        Assert.Equal(new DateOnly(2027, 2, 15), result.Date);
        Assert.Equal("COP", result.CurrencyCode);
        Assert.Equal(1_500_000m, result.Balances.CashAndBanks);
        Assert.Equal(900_000m, result.Balances.AccountsReceivable);
        Assert.Equal(700_000m, result.Balances.AccountsPayable);
        Assert.Equal(1_900_000m, result.Balances.RevenueThisMonth);
        Assert.Equal(1_150_000m, result.Balances.ExpensesThisMonth);
        Assert.Equal(750_000m, result.Balances.ResultThisMonth);
        Assert.NotNull(result.CurrentPeriod);
        Assert.Equal("Febrero 2027", result.CurrentPeriod.Name);
        Assert.Equal(13, result.CurrentPeriod.DaysToClose);
        Assert.Empty(result.Tasks);
        // El repositorio recibe empresa y usuario del contexto, hoy en Bogotá y la ventana de seis meses.
        Assert.NotNull(dashboard.LastCall);
        Assert.Equal(1L, dashboard.LastCall.Value.CompanyId);
        Assert.Equal(10L, dashboard.LastCall.Value.UserId);
        Assert.Equal(new DateOnly(2027, 2, 15), dashboard.LastCall.Value.Today);
        Assert.Equal(new DateOnly(2026, 9, 1), dashboard.LastCall.Value.FlowFrom);
        Assert.Equal(new DateTimeOffset(2027, 2, 15, 5, 0, 0, TimeSpan.Zero), dashboard.LastCall.Value.DayStartUtc);
        Assert.Equal(new DateTimeOffset(2027, 2, 16, 5, 0, 0, TimeSpan.Zero), dashboard.LastCall.Value.DayEndUtc);
    }

    [Fact]
    public async Task GetAsync_SeriesHasSixMonthsWithEmptyMonthsInZero()
    {
        var (service, dashboard) = Build();
        dashboard.NextData = dashboard.NextData with
        {
            FlowByCodeMonth =
            [
                new(2026, 9, "413505", AccountType.Revenue, 0m, 500_000m),
                new(2026, 9, "510506", AccountType.Expense, 200_000m, 0m),
                new(2027, 1, "413505", AccountType.Revenue, 0m, 800_000m),
                new(2027, 2, "510506", AccountType.Expense, 300_000m, 50_000m),
                // Una cuenta de balance con flujo no entra ni a ingresos ni a gastos.
                new(2027, 2, "111005", AccountType.Asset, 900_000m, 0m)
            ]
        };

        var result = await service.GetAsync(companyId: 1, CancellationToken.None);

        Assert.Equal(6, result.MonthlyFlow.Count);
        Assert.Equal(
            [(2026, 9), (2026, 10), (2026, 11), (2026, 12), (2027, 1), (2027, 2)],
            result.MonthlyFlow.Select(m => (m.Year, m.Month)).ToList());
        Assert.Equal(500_000m, result.MonthlyFlow[0].Revenue);
        Assert.Equal(200_000m, result.MonthlyFlow[0].Expenses);
        Assert.Equal(0m, result.MonthlyFlow[1].Revenue);
        Assert.Equal(0m, result.MonthlyFlow[1].Expenses);
        Assert.Equal(800_000m, result.MonthlyFlow[4].Revenue);
        Assert.Equal(0m, result.MonthlyFlow[5].Revenue);
        Assert.Equal(250_000m, result.MonthlyFlow[5].Expenses);
        Assert.Equal(-250_000m, result.Balances.ResultThisMonth);
    }

    [Fact]
    public async Task GetAsync_AllPendings_BecomeTasksOrderedBySeverity()
    {
        var (service, dashboard) = Build();
        dashboard.NextData = new DashboardData(
            OpenPeriods: [Period("Enero 2027", "2027-01-01", "2027-01-31")],
            BalancesByCode: [], FlowByCodeMonth: [],
            DraftEntries: 3, RejectedInvoices: 2, DraftInvoices: 4, PendingReopenRequests: 1,
            OverdueReminders: 5, DueTodayReminders: 2, UnreadNotifications: 7,
            UpcomingReminders: [], Notices: []);

        var result = await service.GetAsync(companyId: 1, CancellationToken.None);

        Assert.Equal(
            ["rejected-invoices", "period-overdue-close", "overdue-reminders",
             "draft-entries", "draft-invoices", "pending-reopen-requests",
             "due-today-reminders", "unread-notifications"],
            result.Tasks.Select(t => t.Kind).ToList());
        Assert.Equal([2, 1, 5, 3, 4, 1, 2, 7], result.Tasks.Select(t => t.Count).ToList());
        Assert.Equal(
            ["high", "high", "high", "medium", "medium", "medium", "medium", "low"],
            result.Tasks.Select(t => t.Severity).ToList());
        Assert.All(result.Tasks, t => Assert.StartsWith("/", t.Link));
        // El período vencido sin cerrar es el actual, con días de cierre negativos.
        Assert.NotNull(result.CurrentPeriod);
        Assert.Equal("Enero 2027", result.CurrentPeriod.Name);
        Assert.Equal(-15, result.CurrentPeriod.DaysToClose);
        Assert.Equal(7, result.UnreadNotifications);
    }

    [Fact]
    public async Task GetAsync_PeriodClosingSoon_AddsTaskAndNoOpenPeriodIsHigh()
    {
        var (service, dashboard) = Build();
        dashboard.NextData = dashboard.NextData with
        {
            OpenPeriods = [Period("Febrero 2027", "2027-02-01", "2027-02-18")]
        };

        var closingSoon = await service.GetAsync(companyId: 1, CancellationToken.None);

        var task = Assert.Single(closingSoon.Tasks);
        Assert.Equal("period-closing-soon", task.Kind);
        Assert.Contains("3 días", task.Detail);

        dashboard.NextData = dashboard.NextData with { OpenPeriods = [] };
        var noPeriod = await service.GetAsync(companyId: 1, CancellationToken.None);

        Assert.Null(noPeriod.CurrentPeriod);
        var noPeriodTask = Assert.Single(noPeriod.Tasks);
        Assert.Equal("no-open-period", noPeriodTask.Kind);
        Assert.Equal("high", noPeriodTask.Severity);
    }

    [Fact]
    public async Task GetAsync_TodayIsBogotaDateNotUtc()
    {
        // 2027-02-16 02:00 UTC todavía es 2027-02-15 21:00 en Bogotá.
        var (service, dashboard) = Build(now: new DateTimeOffset(2027, 2, 16, 2, 0, 0, TimeSpan.Zero));

        var result = await service.GetAsync(companyId: 1, CancellationToken.None);

        Assert.Equal(new DateOnly(2027, 2, 15), result.Date);
        Assert.NotNull(dashboard.LastCall);
        Assert.Equal(new DateOnly(2027, 2, 15), dashboard.LastCall.Value.Today);
    }

    [Fact]
    public async Task GetAsync_RoleOutsideCompany_IsRejected()
    {
        var (service, _) = Build(role: "SuperAdmin");

        await Assert.ThrowsAsync<InsufficientRoleException>(
            () => service.GetAsync(companyId: 1, CancellationToken.None));
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("Accountant")]
    [InlineData("Viewer")]
    public async Task GetAsync_EveryCompanyRoleCanRead(string role)
    {
        var (service, _) = Build(role: role);

        var result = await service.GetAsync(companyId: 1, CancellationToken.None);

        Assert.Equal("COP", result.CurrencyCode);
    }

    [Fact]
    public async Task GetAsync_Mexico_ClassifiesByTemplateCodesAndType()
    {
        var (service, dashboard) = Build(countryCode: "MX");
        dashboard.NextData = dashboard.NextData with
        {
            BalancesByCode =
            [
                new("1010", AccountType.Asset, 100m),
                new("1020", AccountType.Asset, 400m),
                new("1030", AccountType.Asset, 250m),
                new("2010", AccountType.Liability, -180m),
                new("2020", AccountType.Liability, -90m)
            ],
            FlowByCodeMonth =
            [
                new(2027, 2, "4010", AccountType.Revenue, 0m, 1000m),
                new(2027, 2, "5020", AccountType.Expense, 600m, 0m)
            ]
        };

        var result = await service.GetAsync(companyId: 1, CancellationToken.None);

        Assert.Equal("MXN", result.CurrencyCode);
        Assert.Equal(500m, result.Balances.CashAndBanks);
        Assert.Equal(250m, result.Balances.AccountsReceivable);
        Assert.Equal(180m, result.Balances.AccountsPayable);
        Assert.Equal(1000m, result.Balances.RevenueThisMonth);
        Assert.Equal(600m, result.Balances.ExpensesThisMonth);
    }
}
