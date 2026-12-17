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

    private sealed record Seed(long January, long February, long Cash, long Capital, long Currency);

    private static async Task<Seed> SeedAsync(AppDbContext context, long companyId = 1, bool closeJanuary = false)
    {
        var currency = await context.Currencies.SingleAsync(c => c.Code == "MXN");
        var january = AccountingPeriod.Create(companyId, "Enero 2027", new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31));
        var february = AccountingPeriod.Create(companyId, "Febrero 2027", new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28));
        var cash = Account.Create(companyId, "1105", "Caja", AccountNature.Debit, AccountType.Asset, null, true);
        var capital = Account.Create(companyId, "3105", "Capital", AccountNature.Credit, AccountType.Equity, null, true);
        context.AddRange(january, february, cash, capital);
        await context.SaveChangesAsync();
        if (closeJanuary)
        {
            january.Close("tester", DateTimeOffset.UtcNow);
            await context.SaveChangesAsync();
        }
        return new Seed(january.Id, february.Id, cash.Id, capital.Id, currency.Id);
    }

    private static IReadOnlyList<OpeningBalance> Opening(Seed seed, long periodId, decimal amount = 1500.50m, long companyId = 1) =>
    [
        OpeningBalance.Create(companyId, periodId, seed.Cash, seed.Currency, amount, 0m),
        OpeningBalance.Create(companyId, periodId, seed.Capital, seed.Currency, 0m, amount)
    ];

    [Fact]
    public async Task AddOpeningAsync_InOpenPeriod_PersistsEveryLineAndListsThemByPeriod()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        Seed seed;
        await using (var setup = database.NewContext())
            seed = await SeedAsync(setup);

        await using var context = database.NewContext();
        var repository = new OpeningBalanceRepository(context);
        await repository.AddOpeningAsync(1, seed.January, Opening(seed, seed.January), CancellationToken.None);

        var (items, total) = await repository.ListByPeriodAsync(1, seed.January, 1, 50, CancellationToken.None);
        Assert.Equal(2, total);
        Assert.Equal(["1105", "3105"], items.Select(i => i.AccountCode));
        Assert.Equal(1500.50m, items[0].DebitAmount);
        Assert.Equal("MXN", items[0].CurrencyCode);
    }

    [Fact]
    public async Task AddOpeningAsync_InClosedPeriod_ThrowsPeriodClosed()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        Seed seed;
        await using (var setup = database.NewContext())
            seed = await SeedAsync(setup, closeJanuary: true);

        await using var context = database.NewContext();
        await Assert.ThrowsAsync<OpeningBalancePeriodClosedException>(() => new OpeningBalanceRepository(context)
            .AddOpeningAsync(1, seed.January, Opening(seed, seed.January), CancellationToken.None));
    }

    [Fact]
    public async Task AddOpeningAsync_WhenTheCompanyAlreadyHasAnOpeningInAnotherPeriod_ThrowsAlreadyLoaded()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        Seed seed;
        await using (var setup = database.NewContext())
            seed = await SeedAsync(setup);
        await using (var first = database.NewContext())
            await new OpeningBalanceRepository(first).AddOpeningAsync(1, seed.January, Opening(seed, seed.January), CancellationToken.None);

        await using var context = database.NewContext();
        await Assert.ThrowsAsync<CompanyOpeningAlreadyLoadedException>(() => new OpeningBalanceRepository(context)
            .AddOpeningAsync(1, seed.February, Opening(seed, seed.February, 10m), CancellationToken.None));

        await using var verify = database.NewContext();
        Assert.Equal(2, await verify.OpeningBalances.CountAsync());
    }

    [Fact]
    public async Task AddOpeningAsync_OpeningOfAnotherCompany_DoesNotBlockIt()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        Seed seed, otherSeed;
        await using (var setup = database.NewContext())
            seed = await SeedAsync(setup);
        await using (var otherSetup = database.NewContext(companyId: 2))
            otherSeed = await SeedAsync(otherSetup, companyId: 2);
        await using (var other = database.NewContext(companyId: 2))
            await new OpeningBalanceRepository(other)
                .AddOpeningAsync(2, otherSeed.January, Opening(otherSeed, otherSeed.January, companyId: 2), CancellationToken.None);

        await using var context = database.NewContext();
        await new OpeningBalanceRepository(context).AddOpeningAsync(1, seed.January, Opening(seed, seed.January), CancellationToken.None);

        await using var verify = database.NewContext();
        Assert.Equal(2, await verify.OpeningBalances.CountAsync());
    }

    [Fact]
    public async Task AddOpeningAsync_TwoConcurrentOpenings_OnlyOneIsSaved()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        Seed seed;
        await using (var setup = database.NewContext())
            seed = await SeedAsync(setup);

        async Task<bool> TryAddAsync(long periodId)
        {
            await using var context = database.NewContext();
            try
            {
                await new OpeningBalanceRepository(context).AddOpeningAsync(1, periodId, Opening(seed, periodId), CancellationToken.None);
                return true;
            }
            catch (CompanyOpeningAlreadyLoadedException)
            {
                return false;
            }
        }

        var results = await Task.WhenAll(TryAddAsync(seed.January), TryAddAsync(seed.February));

        Assert.Single(results, saved => saved);
        await using var verify = database.NewContext();
        Assert.Single(await verify.OpeningBalances.Select(o => o.AccountingPeriodId).Distinct().ToListAsync());
    }

    [Fact]
    public async Task ReplaceOpeningAsync_BeforePosting_SupersedesPreviousRowsAndListsOnlyCurrent()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        Seed seed;
        await using (var setup = database.NewContext())
            seed = await SeedAsync(setup);
        await using (var first = database.NewContext())
            await new OpeningBalanceRepository(first).AddOpeningAsync(1, seed.January, Opening(seed, seed.January), CancellationToken.None);

        await using var context = database.NewContext();
        var repository = new OpeningBalanceRepository(context);
        await repository.ReplaceOpeningAsync(1, seed.January, Opening(seed, seed.January, 2000m), CancellationToken.None);

        var (items, total) = await repository.ListByPeriodAsync(1, seed.January, 1, 50, CancellationToken.None);
        Assert.Equal(2, total);
        Assert.Equal(2000m, items[0].DebitAmount);

        await using var verify = database.NewContext();
        Assert.Equal(4, await verify.OpeningBalances.CountAsync());
        Assert.Equal(2, await verify.OpeningBalances.CountAsync(o => o.IsCurrent));
        Assert.Equal(2, await verify.OpeningBalances.CountAsync(o => !o.IsCurrent));
    }

    [Fact]
    public async Task AddOpeningAsync_AfterPostingAnEntry_ThrowsOpeningAfterPosting()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        Seed seed;
        await using (var setup = database.NewContext())
        {
            seed = await SeedAsync(setup);
            var voucherType = VoucherType.Create(1, "DIA", "Diario", VoucherNumberingMode.Automatic);
            setup.VoucherTypes.Add(voucherType);
            await setup.SaveChangesAsync();
            var entry = JournalEntry.Create(1, voucherType.Id, seed.January, new DateOnly(2027, 1, 10), "Venta");
            entry.AddLine(seed.Cash, null, null, seed.Currency, 100m, 0m);
            entry.AddLine(seed.Capital, null, null, seed.Currency, 0m, 100m);
            entry.Post(DateTimeOffset.UtcNow, "tester");
            setup.JournalEntries.Add(entry);
            await setup.SaveChangesAsync();
        }

        await using var context = database.NewContext();
        await Assert.ThrowsAsync<OpeningAfterPostingException>(() => new OpeningBalanceRepository(context)
            .AddOpeningAsync(1, seed.January, Opening(seed, seed.January), CancellationToken.None));
    }
}
