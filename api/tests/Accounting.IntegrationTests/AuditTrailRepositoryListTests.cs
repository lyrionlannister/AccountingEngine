using Microsoft.EntityFrameworkCore;
using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Repositories;

namespace Accounting.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class AuditTrailRepositoryListTests : IAsyncLifetime
{
    private const long CompanyId = 1;
    private const long OtherCompanyId = 2;

    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public AuditTrailRepositoryListTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private sealed record Seed(JournalEntry Entry, AccountingPeriod Period, Account DebitAccount);

    private static async Task<Seed> SeedAsync(TestDatabase database)
    {
        await using var context = database.NewContext(CompanyId);

        var currency = await context.Currencies.SingleAsync(c => c.Code == "MXN");
        var debit = Account.Create(CompanyId, "1000", "Caja", AccountNature.Debit, AccountType.Asset, null, true);
        var credit = Account.Create(CompanyId, "4000", "Ingresos", AccountNature.Credit, AccountType.Revenue, null, true);
        context.Accounts.AddRange(debit, credit);
        var voucherType = VoucherType.Create(CompanyId, "DIA", "Diario", VoucherNumberingMode.Manual);
        context.VoucherTypes.Add(voucherType);
        var period = AccountingPeriod.Create(CompanyId, "2026-01", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
        context.AccountingPeriods.Add(period);
        await context.SaveChangesAsync();

        var entry = JournalEntry.Create(CompanyId, voucherType.Id, period.Id, new DateOnly(2026, 1, 15), "Venta");
        entry.AddLine(debit.Id, null, null, currency.Id, 100m, 0m);
        entry.AddLine(credit.Id, null, null, currency.Id, 0m, 100m);
        entry.AssignSequenceNumber(1);
        entry.Post(DateTimeOffset.UtcNow, "tester");
        context.JournalEntries.Add(entry);
        await context.SaveChangesAsync();

        var snapshot = AccountBalanceSnapshot.Create(CompanyId, period.Id, debit.Id, currencyId: null, 100m, 0m, DateTimeOffset.UtcNow);
        context.AccountBalanceSnapshots.Add(snapshot);
        await context.SaveChangesAsync();

        var writer = new AuditTrailWriter(context);
        writer.Record(AuditOperation.JournalEntryPosted, CompanyId, "ana", entry, At(2026, 1, 15, 10));
        writer.Record(AuditOperation.PeriodClosed, CompanyId, "luis", period, At(2026, 2, 1, 9), "Cierre mensual");
        writer.Record(AuditOperation.AccountBalanceRecalculated, CompanyId, "sistema", snapshot, At(2026, 1, 20, 12));
        await context.SaveChangesAsync();

        await using var otherContext = database.NewContext(OtherCompanyId);
        var otherPeriod = AccountingPeriod.Create(OtherCompanyId, "2026-01", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
        otherContext.AccountingPeriods.Add(otherPeriod);
        await otherContext.SaveChangesAsync();
        new AuditTrailWriter(otherContext).Record(AuditOperation.PeriodClosed, OtherCompanyId, "intruso", otherPeriod, At(2026, 1, 31, 23));
        await otherContext.SaveChangesAsync();

        return new Seed(entry, period, debit);
    }

    private static DateTimeOffset At(int year, int month, int day, int hour) => new(year, month, day, hour, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ListAsync_ReturnsOnlyCompanyEvents_NewestFirst_WithResolvedReferences()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        var seed = await SeedAsync(database);
        await using var context = database.NewContext(CompanyId);
        var repository = new AuditTrailRepository(context);

        var (items, totalItems) = await repository.ListAsync(
            CompanyId, journalEntryId: null, operation: null, from: null, to: null, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(3, totalItems);
        Assert.Equal(
            new[] { AuditOperation.PeriodClosed, AuditOperation.AccountBalanceRecalculated, AuditOperation.JournalEntryPosted },
            items.Select(i => i.Operation));
        Assert.DoesNotContain(items, i => i.Actor == "intruso");

        var closed = items[0];
        Assert.Equal(seed.Period.PublicId, closed.AccountingPeriodPublicId);
        Assert.Null(closed.JournalEntryPublicId);
        Assert.Equal("Cierre mensual", closed.Notes);

        var recalculated = items[1];
        Assert.Equal(seed.DebitAccount.PublicId, recalculated.AccountPublicId);
        Assert.Equal(seed.Period.PublicId, recalculated.AccountingPeriodPublicId);

        var posted = items[2];
        Assert.Equal(seed.Entry.PublicId, posted.JournalEntryPublicId);
        Assert.Equal("ana", posted.Actor);
    }

    [Fact]
    public async Task ListAsync_FiltersByEntryOperationAndDateRange()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        var seed = await SeedAsync(database);
        await using var context = database.NewContext(CompanyId);
        var repository = new AuditTrailRepository(context);

        var (byEntry, byEntryTotal) = await repository.ListAsync(
            CompanyId, seed.Entry.Id, null, null, null, 1, 50, CancellationToken.None);
        Assert.Equal(1, byEntryTotal);
        Assert.Equal(AuditOperation.JournalEntryPosted, Assert.Single(byEntry).Operation);

        var (byOperation, _) = await repository.ListAsync(
            CompanyId, null, AuditOperation.PeriodClosed, null, null, 1, 50, CancellationToken.None);
        Assert.Equal("luis", Assert.Single(byOperation).Actor);

        // `to` es inclusivo: el evento del 2026-01-20 12:00 UTC entra con to = 2026-01-20.
        var (byRange, byRangeTotal) = await repository.ListAsync(
            CompanyId, null, null, new DateOnly(2026, 1, 16), new DateOnly(2026, 1, 20), 1, 50, CancellationToken.None);
        Assert.Equal(1, byRangeTotal);
        Assert.Equal(AuditOperation.AccountBalanceRecalculated, Assert.Single(byRange).Operation);
    }

    [Fact]
    public async Task ListAsync_Paginates()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await SeedAsync(database);
        await using var context = database.NewContext(CompanyId);
        var repository = new AuditTrailRepository(context);

        var (page2, total) = await repository.ListAsync(CompanyId, null, null, null, null, page: 2, pageSize: 2, CancellationToken.None);

        Assert.Equal(3, total);
        Assert.Equal(AuditOperation.JournalEntryPosted, Assert.Single(page2).Operation);
    }
}
