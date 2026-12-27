using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Persistence;
using Accounting.Repositories;
using Accounting.Services;
using Microsoft.EntityFrameworkCore;

namespace Accounting.IntegrationTests;

/// <summary>
/// Contabilizar y revertir dejan los saldos (snapshots) de las cuentas tocadas iguales a la suma de sus líneas
/// contabilizadas, en la misma transacción del asiento, sin depender del endpoint de recálculo (§5.7).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PostingUpdatesBalancesTests : IAsyncLifetime
{
    private const long CompanyId = 1;
    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public PostingUpdatesBalancesTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private sealed record Seed(long Cash, long Revenue, long Period, long AutomaticVoucherType, long ManualVoucherType, long Currency);

    private static async Task<Seed> SeedAsync(AppDbContext context)
    {
        var cash = Account.Create(CompanyId, "1105", "Caja", AccountNature.Debit, AccountType.Asset, null, true);
        var revenue = Account.Create(CompanyId, "4105", "Ventas", AccountNature.Credit, AccountType.Revenue, null, true);
        var period = AccountingPeriod.Create(CompanyId, "2027-01", new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31));
        var automatic = VoucherType.Create(CompanyId, "DIA", "Diario", VoucherNumberingMode.Automatic);
        var manual = VoucherType.Create(CompanyId, "MAN", "Manual", VoucherNumberingMode.Manual);
        context.AddRange(cash, revenue, period, automatic, manual);
        await context.SaveChangesAsync();
        var currency = await context.Currencies.SingleAsync(c => c.Code == "MXN");
        return new Seed(cash.Id, revenue.Id, period.Id, automatic.Id, manual.Id, currency.Id);
    }

    private static PostJournalEntryService PostService(AppDbContext context) => new(
        new JournalEntryRepository(context), new AccountingPeriodRepository(context), new VoucherTypeRepository(context),
        new AccountRepository(context), new CostCenterRepository(context), new PartyRepository(context), new CurrencyRepository(context), new AuditTrailWriter(context),
        new FixedCurrentCompanyContext(CompanyId));

    private static PostJournalEntryRequest Sale(Seed seed, decimal amount, long? voucherType = null, long? sequence = null) => new(
        CompanyId, voucherType ?? seed.AutomaticVoucherType, seed.Period, new DateOnly(2027, 1, 15), "Venta", "tester",
        new List<JournalEntryLineRequest>
        {
            new(seed.Cash, null, null, seed.Currency, amount, 0m),
            new(seed.Revenue, null, null, seed.Currency, 0m, amount)
        },
        SequenceNumber: sequence);

    private static async Task<(decimal Debit, decimal Credit)?> SnapshotAsync(TestDatabase database, long periodId, long accountId)
    {
        await using var context = database.NewContext();
        var snapshot = await context.AccountBalanceSnapshots.AsNoTracking()
            .SingleOrDefaultAsync(s => s.AccountingPeriodId == periodId && s.AccountId == accountId);
        return snapshot is null ? null : (snapshot.DebitTotal, snapshot.CreditTotal);
    }

    [Fact]
    public async Task Post_WithAutomaticNumbering_UpdatesSnapshotsOfTouchedAccounts()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        Seed seed;
        await using (var setup = database.NewContext())
            seed = await SeedAsync(setup);

        await using (var context = database.NewContext())
        {
            await PostService(context).PostAsync(Sale(seed, 100m), CancellationToken.None);
            await PostService(context).PostAsync(Sale(seed, 50.25m), CancellationToken.None);
        }

        Assert.Equal((150.25m, 0m), await SnapshotAsync(database, seed.Period, seed.Cash));
        Assert.Equal((0m, 150.25m), await SnapshotAsync(database, seed.Period, seed.Revenue));
    }

    [Fact]
    public async Task Post_WithManualNumbering_UpdatesSnapshots()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        Seed seed;
        await using (var setup = database.NewContext())
            seed = await SeedAsync(setup);

        await using (var context = database.NewContext())
            await PostService(context).PostAsync(Sale(seed, 80m, seed.ManualVoucherType, sequence: 10), CancellationToken.None);

        Assert.Equal((80m, 0m), await SnapshotAsync(database, seed.Period, seed.Cash));
    }

    [Fact]
    public async Task Reverse_UpdatesSnapshotsSoTheAccountNetsToZero()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        Seed seed;
        await using (var setup = database.NewContext())
            seed = await SeedAsync(setup);

        await using (var context = database.NewContext())
        {
            var posted = await PostService(context).PostAsync(Sale(seed, 100m), CancellationToken.None);
            var postedId = await context.JournalEntries.Where(e => e.PublicId == posted.PublicId).Select(e => e.Id).SingleAsync();
            var reverse = new ReverseJournalEntryService(
                new JournalEntryRepository(context), new AccountingPeriodRepository(context), new VoucherTypeRepository(context),
                new CurrencyRepository(context), new AuditTrailWriter(context), new FixedCurrentCompanyContext(CompanyId));
            await reverse.ReverseAsync(
                new ReverseJournalEntryRequest(CompanyId, postedId, new DateOnly(2027, 1, 16), "Reversa", "tester"), CancellationToken.None);
        }

        Assert.Equal((100m, 100m), await SnapshotAsync(database, seed.Period, seed.Cash));
        Assert.Equal((100m, 100m), await SnapshotAsync(database, seed.Period, seed.Revenue));
    }

    [Fact]
    public async Task Post_CorrectsAStaleSnapshot_AndDoesNotAuditTheAutomaticRecalculation()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        Seed seed;
        await using (var setup = database.NewContext())
        {
            seed = await SeedAsync(setup);
            // Snapshot desactualizado de antes del cambio: no coincide con ninguna línea.
            setup.AccountBalanceSnapshots.Add(AccountBalanceSnapshot.Create(CompanyId, seed.Period, seed.Cash, currencyId: null, 999m, 1m, DateTimeOffset.UtcNow));
            await setup.SaveChangesAsync();
        }

        await using (var context = database.NewContext())
            await PostService(context).PostAsync(Sale(seed, 40m), CancellationToken.None);

        Assert.Equal((40m, 0m), await SnapshotAsync(database, seed.Period, seed.Cash));
        await using var verify = database.NewContext();
        Assert.Equal(0, await verify.AuditTrailEntries.CountAsync(a => a.Operation == AuditOperation.AccountBalanceRecalculated));
        Assert.Equal(1, await verify.AuditTrailEntries.CountAsync(a => a.Operation == AuditOperation.JournalEntryPosted));
    }

    [Fact]
    public async Task ConcurrentPostsOnTheSameAccounts_LeaveCorrectSnapshots()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        Seed seed;
        await using (var setup = database.NewContext())
            seed = await SeedAsync(setup);

        async Task PostAsync(decimal amount)
        {
            await using var context = database.NewContext();
            await PostService(context).PostAsync(Sale(seed, amount), CancellationToken.None);
        }

        await Task.WhenAll(Enumerable.Range(1, 6).Select(i => PostAsync(i * 10m)));

        Assert.Equal((210m, 0m), await SnapshotAsync(database, seed.Period, seed.Cash));
        Assert.Equal((0m, 210m), await SnapshotAsync(database, seed.Period, seed.Revenue));
    }

    [Fact]
    public async Task ManualRecalculationConcurrentWithPosting_DoesNotFailAndEndsConsistent()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        Seed seed;
        await using (var setup = database.NewContext())
            seed = await SeedAsync(setup);

        async Task PostAsync()
        {
            await using var context = database.NewContext();
            await PostService(context).PostAsync(Sale(seed, 25m), CancellationToken.None);
        }

        async Task RecalculateAsync()
        {
            await using var context = database.NewContext();
            var service = new RecalculateAccountBalanceSnapshotService(
                new AccountingPeriodRepository(context), new AccountBalanceSnapshotRepository(context), new AuditTrailWriter(context),
                new FixedCurrentCompanyContext(CompanyId));
            await service.RecalculateAsync(new RecalculateAccountBalanceSnapshotRequest(CompanyId, seed.Period, seed.Cash, "tester"), CancellationToken.None);
        }

        await Task.WhenAll(PostAsync(), RecalculateAsync(), PostAsync(), RecalculateAsync());

        Assert.Equal((50m, 0m), await SnapshotAsync(database, seed.Period, seed.Cash));
    }
}
