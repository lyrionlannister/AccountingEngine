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
}
