using Microsoft.EntityFrameworkCore;
using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Persistence;
using Accounting.Repositories;
using Accounting.Services;

namespace Accounting.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class OpeningBalanceRepositoryTests : IAsyncLifetime
{
    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public OpeningBalanceRepositoryTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private sealed record Seed(long PeriodId, long AccountId, long CurrencyId);

    private static async Task<Seed> SeedAsync(AppDbContext context, bool closePeriod = false)
    {
        var currency = await context.Currencies.SingleAsync(c => c.Code == "MXN");
        var period = AccountingPeriod.Create(1, "Enero 2027", new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31));
        context.AccountingPeriods.Add(period);
        var account = Account.Create(1, "1105", "Caja", AccountNature.Debit, AccountType.Asset, null, true);
        context.Accounts.Add(account);
        await context.SaveChangesAsync();
        if (closePeriod)
        {
            period.Close("tester", DateTimeOffset.UtcNow);
            await context.SaveChangesAsync();
        }
        return new Seed(period.Id, account.Id, currency.Id);
    }

    [Fact]
    public async Task AddAsync_InOpenPeriod_PersistsAndIsListedByPeriod()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        Seed seed;
        await using (var setup = database.NewContext())
            seed = await SeedAsync(setup);

        await using var context = database.NewContext();
        var repository = new OpeningBalanceRepository(context);
        await repository.AddAsync(OpeningBalance.Create(1, seed.PeriodId, seed.AccountId, seed.CurrencyId, 1500.50m, 0m), CancellationToken.None);

        var (items, total) = await repository.ListByPeriodAsync(1, seed.PeriodId, 1, 50, CancellationToken.None);
        Assert.Equal(1, total);
        var item = Assert.Single(items);
        Assert.Equal("1105", item.AccountCode);
        Assert.Equal("MXN", item.CurrencyCode);
        Assert.Equal(1500.50m, item.DebitAmount);
    }

    [Fact]
    public async Task AddAsync_InClosedPeriod_ThrowsPeriodClosed()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        Seed seed;
        await using (var setup = database.NewContext())
            seed = await SeedAsync(setup, closePeriod: true);

        await using var context = database.NewContext();
        await Assert.ThrowsAsync<OpeningBalancePeriodClosedException>(() => new OpeningBalanceRepository(context)
            .AddAsync(OpeningBalance.Create(1, seed.PeriodId, seed.AccountId, seed.CurrencyId, 100m, 0m), CancellationToken.None));
    }

    [Fact]
    public async Task AddAsync_SecondBalanceForSameAccountAndPeriod_ThrowsAlreadyExists()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        Seed seed;
        await using (var setup = database.NewContext())
            seed = await SeedAsync(setup);
        await using (var first = database.NewContext())
            await new OpeningBalanceRepository(first)
                .AddAsync(OpeningBalance.Create(1, seed.PeriodId, seed.AccountId, seed.CurrencyId, 100m, 0m), CancellationToken.None);

        await using var context = database.NewContext();
        await Assert.ThrowsAsync<OpeningBalanceAlreadyExistsException>(() => new OpeningBalanceRepository(context)
            .AddAsync(OpeningBalance.Create(1, seed.PeriodId, seed.AccountId, seed.CurrencyId, 0m, 50m), CancellationToken.None));
    }
}
