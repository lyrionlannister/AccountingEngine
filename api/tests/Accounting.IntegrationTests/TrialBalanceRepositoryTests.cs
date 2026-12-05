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
        context.AccountBalanceSnapshots.Add(
            AccountBalanceSnapshot.Create(companyId, period.Id, withSnapshot.Id, 100m, 0m, calculatedAt));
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
        context.AccountBalanceSnapshots.Add(AccountBalanceSnapshot.Create(companyId, period.Id, cash.Id, 200m, 50m, DateTimeOffset.UtcNow));
        context.AccountBalanceSnapshots.Add(AccountBalanceSnapshot.Create(companyId, period.Id, revenue.Id, 0m, 150m, DateTimeOffset.UtcNow));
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
}
