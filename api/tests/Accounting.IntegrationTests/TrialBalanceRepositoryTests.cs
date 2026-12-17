using Microsoft.EntityFrameworkCore;
using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Repositories;

namespace Accounting.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class TrialBalanceRepositoryTests : IAsyncLifetime
{
    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public TrialBalanceRepositoryTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task ListTrialBalanceAsync_IncludesAccountsWithoutSnapshot_AsZeroWithNullCalculatedAt()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();

        const long companyId = 1;
        var withSnapshot = Account.Create(companyId, "1000", "Caja", AccountNature.Debit, AccountType.Asset, null, true);
        var withoutSnapshot = Account.Create(companyId, "4000", "Ingresos", AccountNature.Credit, AccountType.Revenue, null, true);
        var period = AccountingPeriod.Create(companyId, "2026-01", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
        context.Accounts.AddRange(withSnapshot, withoutSnapshot);
        context.AccountingPeriods.Add(period);
        await context.SaveChangesAsync();

        var calculatedAt = DateTimeOffset.UtcNow;
        var currency = await context.Currencies.SingleAsync(c => c.Code == "MXN");
        context.AccountBalanceSnapshots.Add(
            AccountBalanceSnapshot.Create(companyId, period.Id, withSnapshot.Id, currency.Id, 100m, 0m, calculatedAt));
        await context.SaveChangesAsync();

        var repository = new AccountBalanceSnapshotRepository(context);

        var (items, totalItems) = await repository.ListTrialBalanceAsync(companyId, period.Id, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(2, totalItems);
        var snapshotLine = Assert.Single(items, i => i.AccountCode == "1000");
        Assert.Equal(100m, snapshotLine.DebitTotal);
        Assert.NotNull(snapshotLine.CalculatedAt);

        var emptyLine = Assert.Single(items, i => i.AccountCode == "4000");
        Assert.Equal(0m, emptyLine.DebitTotal);
        Assert.Equal(0m, emptyLine.CreditTotal);
        Assert.Null(emptyLine.CalculatedAt);
    }

    [Fact]
    public async Task ListTrialBalanceAsync_IncludesAccountDataAndOpeningBalances_AndTotalsCoverWholePeriod()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();

        const long companyId = 1;
        var currency = await context.Currencies.SingleAsync(c => c.Code == "MXN");
        var cash = Account.Create(companyId, "1000", "Caja", AccountNature.Debit, AccountType.Asset, null, true);
        var revenue = Account.Create(companyId, "4000", "Ingresos", AccountNature.Credit, AccountType.Revenue, null, true);
        var period = AccountingPeriod.Create(companyId, "2026-01", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
        var otherPeriod = AccountingPeriod.Create(companyId, "2026-02", new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28));
        context.Accounts.AddRange(cash, revenue);
        context.AccountingPeriods.AddRange(period, otherPeriod);
        await context.SaveChangesAsync();

        context.OpeningBalances.Add(OpeningBalance.Create(companyId, period.Id, cash.Id, currency.Id, 500m, 0m));
        context.OpeningBalances.Add(OpeningBalance.Create(companyId, otherPeriod.Id, cash.Id, currency.Id, 999m, 0m));
        context.AccountBalanceSnapshots.Add(AccountBalanceSnapshot.Create(companyId, period.Id, cash.Id, currency.Id, 200m, 50m, DateTimeOffset.UtcNow));
        context.AccountBalanceSnapshots.Add(AccountBalanceSnapshot.Create(companyId, period.Id, revenue.Id, currency.Id, 0m, 150m, DateTimeOffset.UtcNow));
        await context.SaveChangesAsync();

        var repository = new AccountBalanceSnapshotRepository(context);

        var (items, _) = await repository.ListTrialBalanceAsync(companyId, period.Id, page: 1, pageSize: 1, CancellationToken.None);
        var cashLine = Assert.Single(items);
        Assert.Equal("Caja", cashLine.AccountName);
        Assert.Equal(AccountNature.Debit, cashLine.Nature);
        Assert.Equal(AccountType.Asset, cashLine.Type);
        Assert.Equal(500m, cashLine.OpeningDebit);
        Assert.Equal(0m, cashLine.OpeningCredit);
        Assert.Equal(200m, cashLine.DebitTotal);

        var totals = await repository.GetTrialBalanceTotalsAsync(companyId, period.Id, CancellationToken.None);
        Assert.Equal(500m, totals.OpeningDebit);
        Assert.Equal(0m, totals.OpeningCredit);
        Assert.Equal(200m, totals.DebitTotal);
        Assert.Equal(200m, totals.CreditTotal);
    }
    [Fact]
    public async Task TrialBalance_CarriesForwardOpeningAndPriorMovements_AsANetOpeningBalance()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();

        const long companyId = 1;
        var currency = await context.Currencies.SingleAsync(c => c.Code == "MXN");
        var cash = Account.Create(companyId, "1000", "Caja", AccountNature.Debit, AccountType.Asset, null, true);
        var capital = Account.Create(companyId, "3000", "Capital", AccountNature.Credit, AccountType.Equity, null, true);
        var revenue = Account.Create(companyId, "4000", "Ingresos", AccountNature.Credit, AccountType.Revenue, null, true);
        var expense = Account.Create(companyId, "5000", "Gastos", AccountNature.Debit, AccountType.Expense, null, true);
        var january = AccountingPeriod.Create(companyId, "2026-01", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
        var february = AccountingPeriod.Create(companyId, "2026-02", new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28));
        var march = AccountingPeriod.Create(companyId, "2026-03", new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31));
        context.Accounts.AddRange(cash, capital, revenue, expense);
        // Se insertan fuera de orden: el arrastre depende de las fechas, no del id.
        context.AccountingPeriods.AddRange(march, january, february);
        await context.SaveChangesAsync();

        var now = DateTimeOffset.UtcNow;
        context.OpeningBalances.AddRange(
            OpeningBalance.Create(companyId, january.Id, cash.Id, currency.Id, 500m, 0m),
            OpeningBalance.Create(companyId, january.Id, capital.Id, currency.Id, 0m, 500m));
        context.AccountBalanceSnapshots.AddRange(
            AccountBalanceSnapshot.Create(companyId, january.Id, cash.Id, currency.Id, 200m, 50m, now),
            AccountBalanceSnapshot.Create(companyId, january.Id, revenue.Id, currency.Id, 0m, 150m, now),
            AccountBalanceSnapshot.Create(companyId, february.Id, cash.Id, currency.Id, 0m, 400m, now),
            AccountBalanceSnapshot.Create(companyId, february.Id, expense.Id, currency.Id, 400m, 0m, now),
            AccountBalanceSnapshot.Create(companyId, march.Id, cash.Id, currency.Id, 10m, 0m, now));
        await context.SaveChangesAsync();

        var repository = new AccountBalanceSnapshotRepository(context);

        var (febItems, _) = await repository.ListTrialBalanceAsync(companyId, february.Id, 1, 50, CancellationToken.None);
        Assert.Equal((650m, 0m), Opening(febItems, "1000"));
        Assert.Equal((0m, 500m), Opening(febItems, "3000"));
        Assert.Equal((0m, 150m), Opening(febItems, "4000"));
        Assert.Equal((0m, 0m), Opening(febItems, "5000"));
        Assert.Equal(400m, febItems.Single(i => i.AccountCode == "1000").CreditTotal);

        var (marItems, _) = await repository.ListTrialBalanceAsync(companyId, march.Id, 1, 50, CancellationToken.None);
        Assert.Equal((250m, 0m), Opening(marItems, "1000"));
        Assert.Equal((400m, 0m), Opening(marItems, "5000"));

        var marTotals = await repository.GetTrialBalanceTotalsAsync(companyId, march.Id, CancellationToken.None);
        Assert.Equal(650m, marTotals.OpeningDebit);
        Assert.Equal(650m, marTotals.OpeningCredit);
        Assert.Equal(10m, marTotals.DebitTotal);

        var cashOpening = await repository.GetOpeningNetsAsync(companyId, march.Id, [cash.Id], CancellationToken.None);
        Assert.Equal(250m, cashOpening[cash.Id]);
    }

    [Fact]
    public async Task TrialBalance_OfACreditBalanceAsset_ShowsTheOpeningOnTheCreditSide()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();

        const long companyId = 1;
        var bank = Account.Create(companyId, "1100", "Bancos", AccountNature.Debit, AccountType.Asset, null, true);
        var january = AccountingPeriod.Create(companyId, "2026-01", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
        var february = AccountingPeriod.Create(companyId, "2026-02", new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28));
        context.Accounts.Add(bank);
        context.AccountingPeriods.AddRange(january, february);
        await context.SaveChangesAsync();
        var currency = await context.Currencies.SingleAsync(c => c.Code == "MXN");
        context.AccountBalanceSnapshots.Add(AccountBalanceSnapshot.Create(companyId, january.Id, bank.Id, currency.Id, 100m, 130m, DateTimeOffset.UtcNow));
        await context.SaveChangesAsync();

        var (items, _) = await new AccountBalanceSnapshotRepository(context)
            .ListTrialBalanceAsync(companyId, february.Id, 1, 50, CancellationToken.None);

        Assert.Equal((0m, 30m), Opening(items, "1100"));
    }

    private static (decimal Debit, decimal Credit) Opening(IReadOnlyList<Accounting.Models.TrialBalanceLine> items, string code)
    {
        var line = items.Single(i => i.AccountCode == code);
        return (line.OpeningDebit, line.OpeningCredit);
    }
}
