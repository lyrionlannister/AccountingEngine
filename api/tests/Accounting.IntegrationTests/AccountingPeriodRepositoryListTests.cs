using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Repositories;

namespace Accounting.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class AccountingPeriodRepositoryListTests : IAsyncLifetime
{
    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public AccountingPeriodRepositoryListTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task ListAsync_OrdersByStartDate_AndFiltersByCompanyAndStatus()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using var context = database.NewContext();

        const long companyId = 1;
        const long otherCompanyId = 2;
        var february = AccountingPeriod.Create(companyId, "2026-02", new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28));
        var january = AccountingPeriod.Create(companyId, "2026-01", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
        january.Close("tester", DateTimeOffset.UtcNow);
        var fromOtherCompany = AccountingPeriod.Create(otherCompanyId, "2026-01", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
        context.AccountingPeriods.AddRange(february, january, fromOtherCompany);
        await context.SaveChangesAsync();

        var repository = new AccountingPeriodRepository(context);

        var (items, totalItems) = await repository.ListAsync(
            companyId, status: null, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(2, totalItems);
        Assert.Equal(new[] { "2026-01", "2026-02" }, items.Select(p => p.Name));

        var (openOnly, openTotal) = await repository.ListAsync(companyId, PeriodStatus.Open, 1, 50, CancellationToken.None);
        Assert.Equal(1, openTotal);
        Assert.Equal("2026-02", Assert.Single(openOnly).Name);
    }
}
