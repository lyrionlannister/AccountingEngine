using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Persistence;
using Accounting.Repositories;
using Accounting.Services;
using Microsoft.EntityFrameworkCore;

namespace Accounting.IntegrationTests;

/// <summary>
/// Cierre de ejercicio contra Postgres: las pólizas de cierre llevan a cero ingresos y gastos, el resultado pasa a la
/// utilidad acumulada, el último período queda cerrado y el período siguiente arrastra los saldos ya cerrados. Todo
/// en una transacción, serializada contra otros cierres y contra la contabilización.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class CloseFiscalYearTests : IAsyncLifetime
{
    private const long CompanyId = 1;
    private readonly PostgresContainerFixture _fixture;
    private string _postgres = null!;

    public CloseFiscalYearTests(PostgresContainerFixture fixture) => _fixture = fixture;

    public async Task InitializeAsync() => _postgres = await _fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private sealed record Seed(
        long Cash, long Retained, Guid RetainedPublicId, long Revenue, long Expense,
        long Daily, long Closing, Guid ClosingPublicId,
        long FirstHalf, long SecondHalf, long January2027, long Mxn, long Usd);

    private static async Task<Seed> SeedAsync(TestDatabase database)
    {
        await using var context = database.NewContext();
        var cash = Account.Create(CompanyId, "1105", "Caja", AccountNature.Debit, AccountType.Asset, null, true);
        var retained = Account.Create(CompanyId, "3605", "Utilidad acumulada", AccountNature.Credit, AccountType.Equity, null, true);
        var revenue = Account.Create(CompanyId, "4105", "Ventas", AccountNature.Credit, AccountType.Revenue, null, true);
        var expense = Account.Create(CompanyId, "5105", "Gastos", AccountNature.Debit, AccountType.Expense, null, true);
        var daily = VoucherType.Create(CompanyId, "DIA", "Diario", VoucherNumberingMode.Automatic);
        var closing = VoucherType.Create(CompanyId, "CIE", "Cierre", VoucherNumberingMode.Automatic);
        var firstHalf = AccountingPeriod.Create(CompanyId, "2026-S1", new DateOnly(2026, 1, 1), new DateOnly(2026, 6, 30));
        var secondHalf = AccountingPeriod.Create(CompanyId, "2026-S2", new DateOnly(2026, 7, 1), new DateOnly(2026, 12, 31));
        var january = AccountingPeriod.Create(CompanyId, "2027-01", new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31));
        context.AddRange(cash, retained, revenue, expense, daily, closing, firstHalf, secondHalf, january);
        await context.SaveChangesAsync();
        var mxn = await context.Currencies.SingleAsync(c => c.Code == "MXN");
        var usd = await context.Currencies.SingleAsync(c => c.Code == "USD");
        return new Seed(cash.Id, retained.Id, retained.PublicId, revenue.Id, expense.Id, daily.Id, closing.Id, closing.PublicId,
            firstHalf.Id, secondHalf.Id, january.Id, mxn.Id, usd.Id);
    }

    private static PostJournalEntryService PostService(AppDbContext context) => new(
        new JournalEntryRepository(context), new AccountingPeriodRepository(context), new VoucherTypeRepository(context),
        new AccountRepository(context), new CostCenterRepository(context), new PartyRepository(context), new CurrencyRepository(context), new AuditTrailWriter(context),
        new FixedCurrentCompanyContext(CompanyId));

    private static CloseFiscalYearService CloseService(AppDbContext context) => new(
        new FiscalYearClosingRepository(context), new AccountRepository(context), new VoucherTypeRepository(context),
        new CurrencyRepository(context), new AuditTrailWriter(context), new FixedCurrentCompanyContext(CompanyId));

    private static async Task PostAsync(
        TestDatabase database, Seed seed, long period, DateOnly date, long debit, long credit, decimal amount, long? currency = null)
    {
        await using var context = database.NewContext();
        await PostService(context).PostAsync(new PostJournalEntryRequest(
            CompanyId, seed.Daily, period, date, "Movimiento", "tester",
            [
                new JournalEntryLineRequest(debit, null, null, currency ?? seed.Mxn, amount, 0m),
                new JournalEntryLineRequest(credit, null, null, currency ?? seed.Mxn, 0m, amount)
            ]), CancellationToken.None);
    }

    private static async Task CloseFirstHalfAsync(TestDatabase database, Seed seed)
    {
        await using var context = database.NewContext();
        var period = await context.AccountingPeriods.SingleAsync(p => p.Id == seed.FirstHalf);
        period.Close("tester", DateTimeOffset.UtcNow);
        await context.SaveChangesAsync();
    }

    private static async Task<Seed> SeedYearWithProfitAsync(TestDatabase database)
    {
        var seed = await SeedAsync(database);
        await PostAsync(database, seed, seed.FirstHalf, new DateOnly(2026, 3, 10), seed.Cash, seed.Revenue, 1000m);
        await CloseFirstHalfAsync(database, seed);
        await PostAsync(database, seed, seed.SecondHalf, new DateOnly(2026, 9, 5), seed.Expense, seed.Cash, 600m);
        return seed;
    }

    private static CloseFiscalYearRequest Request(Seed seed) => new(2026, seed.RetainedPublicId, seed.ClosingPublicId, "luis");

    [Fact]
    public async Task Close_ZeroesResultsMovesTheProfitToRetainedEarningsAndClosesTheLastPeriod()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        var seed = await SeedYearWithProfitAsync(database);

        FiscalYearClosingDto dto;
        await using (var context = database.NewContext())
            dto = await CloseService(context).CloseAsync(CompanyId, Request(seed), CancellationToken.None);

        await using var verify = database.NewContext();
        var entry = await verify.JournalEntries.AsNoTracking().Include(e => e.Lines)
            .SingleAsync(e => e.SourceModule == "CierreEjercicio");
        Assert.Equal(JournalEntryStatus.Posted, entry.Status);
        Assert.Equal(seed.SecondHalf, entry.AccountingPeriodId);
        Assert.Equal(seed.Closing, entry.VoucherTypeId);
        Assert.Equal(1, entry.SequenceNumber);
        Assert.Equal(new DateOnly(2026, 12, 31), entry.EntryDate);
        Assert.Equal([entry.PublicId], dto.JournalEntryPublicIds);

        var secondHalf = await verify.AccountingPeriods.AsNoTracking().SingleAsync(p => p.Id == seed.SecondHalf);
        Assert.Equal(PeriodStatus.Closed, secondHalf.Status);
        var closing = await verify.FiscalYearClosings.AsNoTracking().SingleAsync();
        Assert.Equal(dto.PublicId, closing.PublicId);

        var operations = await verify.AuditTrailEntries.AsNoTracking()
            .Where(a => a.Operation == AuditOperation.FiscalYearClosed
                || (a.Operation == AuditOperation.PeriodClosed && a.AccountingPeriodId == seed.SecondHalf)
                || (a.Operation == AuditOperation.JournalEntryPosted && a.JournalEntryId == entry.Id))
            .Select(a => a.Operation)
            .ToListAsync();
        Assert.Equal(3, operations.Count);

        // El período siguiente arrastra los saldos ya cerrados: resultados en cero y la utilidad en capital.
        var (items, _) = await new AccountBalanceSnapshotRepository(verify)
            .ListTrialBalanceAsync(CompanyId, seed.January2027, 1, 50, CancellationToken.None);
        Assert.Equal((400m, 0m), Opening(items, "1105"));
        Assert.Equal((0m, 400m), Opening(items, "3605"));
        Assert.Equal((0m, 0m), Opening(items, "4105"));
        Assert.Equal((0m, 0m), Opening(items, "5105"));
    }

    [Fact]
    public async Task Post_InNonBaseCurrency_IsRejected_AndClosingPostsOnlyTheBaseCurrencyEntry()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        var seed = await SeedYearWithProfitAsync(database);

        // Empresa MX: un asiento en USD no entra, ni siquiera para cerrarlo después.
        var ex = await Assert.ThrowsAsync<CurrencyNotBaseCurrencyException>(() =>
            PostAsync(database, seed, seed.SecondHalf, new DateOnly(2026, 10, 1), seed.Cash, seed.Revenue, 50m, seed.Usd));
        Assert.Equal("USD", ex.CurrencyCode);
        Assert.Equal("MXN", ex.BaseCurrencyCode);

        await using (var context = database.NewContext())
            await CloseService(context).CloseAsync(CompanyId, Request(seed), CancellationToken.None);

        await using var verify = database.NewContext();
        var references = await verify.JournalEntries.AsNoTracking()
            .Where(e => e.SourceModule == "CierreEjercicio")
            .OrderBy(e => e.SequenceNumber)
            .Select(e => new { e.SourceReference, e.SequenceNumber })
            .ToListAsync();
        Assert.Equal(["2026-MXN"], references.Select(r => r.SourceReference));

        var closings = await new FiscalYearClosingRepository(verify).ListAsync(CompanyId, CancellationToken.None);
        Assert.Single(Assert.Single(closings).JournalEntryPublicIds);
    }

    [Fact]
    public async Task Close_TheSameYearTwice_ThrowsAlreadyClosed()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        var seed = await SeedYearWithProfitAsync(database);
        await using (var first = database.NewContext())
            await CloseService(first).CloseAsync(CompanyId, Request(seed), CancellationToken.None);

        await using var second = database.NewContext();
        await Assert.ThrowsAsync<FiscalYearAlreadyClosedException>(() =>
            CloseService(second).CloseAsync(CompanyId, Request(seed), CancellationToken.None));
    }

    [Fact]
    public async Task Close_TwoConcurrentClosings_OnlyOneSucceeds()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        var seed = await SeedYearWithProfitAsync(database);

        async Task<bool> TryCloseAsync()
        {
            await using var context = database.NewContext();
            try
            {
                await CloseService(context).CloseAsync(CompanyId, Request(seed), CancellationToken.None);
                return true;
            }
            catch (FiscalYearAlreadyClosedException)
            {
                return false;
            }
        }

        var results = await Task.WhenAll(TryCloseAsync(), TryCloseAsync());

        Assert.Single(results, closed => closed);
        await using var verify = database.NewContext();
        Assert.Equal(1, await verify.JournalEntries.CountAsync(e => e.SourceModule == "CierreEjercicio"));
        Assert.Equal(1, await verify.FiscalYearClosings.CountAsync());
    }

    [Fact]
    public async Task Post_IntoTheLastPeriodAfterTheYearIsClosed_IsRejected()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        var seed = await SeedYearWithProfitAsync(database);
        await using (var context = database.NewContext())
            await CloseService(context).CloseAsync(CompanyId, Request(seed), CancellationToken.None);

        await Assert.ThrowsAsync<AccountingPeriodClosedException>(() =>
            PostAsync(database, seed, seed.SecondHalf, new DateOnly(2026, 12, 20), seed.Expense, seed.Cash, 10m));
    }

    [Fact]
    public async Task Close_WithAnOpenEarlierPeriod_ChangesNothing()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        var seed = await SeedAsync(database);
        await PostAsync(database, seed, seed.FirstHalf, new DateOnly(2026, 3, 10), seed.Cash, seed.Revenue, 1000m);

        await using (var context = database.NewContext())
            await Assert.ThrowsAsync<FiscalYearHasOpenPeriodsException>(() =>
                CloseService(context).CloseAsync(CompanyId, Request(seed), CancellationToken.None));

        await using var verify = database.NewContext();
        Assert.Equal(0, await verify.FiscalYearClosings.CountAsync());
        Assert.Equal(0, await verify.JournalEntries.CountAsync(e => e.SourceModule == "CierreEjercicio"));
        Assert.Equal(PeriodStatus.Open, (await verify.AccountingPeriods.SingleAsync(p => p.Id == seed.SecondHalf)).Status);
    }

    [Fact]
    public async Task AddPeriod_InsideAClosedFiscalYear_IsRejected_ButTheNextYearIsAccepted()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        await using (var context = database.NewContext())
        {
            var retained = Account.Create(CompanyId, "3605", "Utilidad acumulada", AccountNature.Credit, AccountType.Equity, null, true);
            var december = AccountingPeriod.Create(CompanyId, "2026-12", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));
            context.AddRange(retained, december);
            await context.SaveChangesAsync();
            context.FiscalYearClosings.Add(FiscalYearClosing.Create(CompanyId, 2026, retained.Id, december.Id, "luis", DateTimeOffset.UtcNow));
            await context.SaveChangesAsync();
        }

        await using (var context = database.NewContext())
        {
            var ex = await Assert.ThrowsAsync<PeriodInClosedFiscalYearException>(() => new AccountingPeriodRepository(context).AddAsync(
                AccountingPeriod.Create(CompanyId, "2026-H", new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31)), CancellationToken.None));
            Assert.Equal(2026, ex.Year);
        }

        await using (var context = database.NewContext())
            await new AccountingPeriodRepository(context).AddAsync(
                AccountingPeriod.Create(CompanyId, "2027-01", new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31)), CancellationToken.None);

        await using var verify = database.NewContext();
        Assert.Equal(["2026-12", "2027-01"], await verify.AccountingPeriods.OrderBy(p => p.StartDate).Select(p => p.Name).ToListAsync());
    }

    [Fact]
    public async Task ApproveReopen_OfAPeriodInAClosedFiscalYear_IsRejectedAndThePeriodStaysClosed()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        var seed = await SeedYearWithProfitAsync(database);
        await using (var context = database.NewContext())
            await CloseService(context).CloseAsync(CompanyId, Request(seed), CancellationToken.None);

        long reopenRequestId;
        await using (var context = database.NewContext())
        {
            var reopenRequest = PeriodReopenRequest.Create(CompanyId, seed.FirstHalf, "Ajuste", "ana", DateTimeOffset.UtcNow);
            context.PeriodReopenRequests.Add(reopenRequest);
            await context.SaveChangesAsync();
            reopenRequestId = reopenRequest.Id;
        }

        await using (var context = database.NewContext())
        {
            var resolve = new ResolvePeriodReopenService(
                new PeriodReopenRequestRepository(context), new AccountingPeriodRepository(context), new AuditTrailWriter(context),
                new FiscalYearClosingRepository(context), new FixedCurrentCompanyContext(CompanyId));
            await Assert.ThrowsAsync<PeriodInClosedFiscalYearException>(() => resolve.ResolveAsync(
                new ResolvePeriodReopenRequest(CompanyId, reopenRequestId, Approve: true, ResolvedBy: "luis"), CancellationToken.None));
        }

        await using var verify = database.NewContext();
        Assert.Equal(PeriodStatus.Closed, (await verify.AccountingPeriods.SingleAsync(p => p.Id == seed.FirstHalf)).Status);
        Assert.Equal(PeriodReopenRequestStatus.Pending, (await verify.PeriodReopenRequests.SingleAsync(r => r.Id == reopenRequestId)).Status);
    }

    private static (decimal Debit, decimal Credit) Opening(IReadOnlyList<Accounting.Models.TrialBalanceLine> items, string code)
    {
        var line = items.Single(i => i.AccountCode == code);
        return (line.OpeningDebit, line.OpeningCredit);
    }

    [Fact]
    public async Task ListClosings_IgnoresForgedOrMalformedClosingReferences()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        var seed = await SeedYearWithProfitAsync(database);

        // Filas legadas/suplantadas sembradas directo en BD (el servicio ya no las deja crear): referencia nula,
        // rara y de otra moneda. El listado no debe romperse ni incluirlas.
        await using (var forge = database.NewContext())
        {
            foreach (var reference in new string?[] { null, "basura", "2026-USD", "2026" })
            {
                var forged = JournalEntry.Create(
                    CompanyId, seed.Daily, seed.SecondHalf, new DateOnly(2026, 12, 31),
                    "Suplantado", "CierreEjercicio", reference);
                forged.AddLine(seed.Cash, null, null, seed.Mxn, 1m, 0m);
                forged.AddLine(seed.Revenue, null, null, seed.Mxn, 0m, 1m);
                forged.Post(DateTimeOffset.UtcNow, "intruso");
                forge.JournalEntries.Add(forged);
            }
            await forge.SaveChangesAsync();
        }

        await using (var context = database.NewContext())
            await CloseService(context).CloseAsync(CompanyId, Request(seed), CancellationToken.None);

        await using var verify = database.NewContext();
        var closings = await new FiscalYearClosingRepository(verify).ListAsync(CompanyId, CancellationToken.None);
        Assert.Single(Assert.Single(closings).JournalEntryPublicIds);
    }

    [Fact]
    public async Task Post_BackdatedBeforeAClosedPeriod_IsRejected()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        var seed = await SeedAsync(database);

        // Se cierra el segundo semestre directo en BD; contabilizar en el primero (abierto, anterior) retrodata.
        await using (var close = database.NewContext())
        {
            var secondHalf = await close.AccountingPeriods.SingleAsync(p => p.Id == seed.SecondHalf);
            secondHalf.Close("tester", DateTimeOffset.UtcNow);
            await close.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<EntryBackdatedAfterClosedPeriodException>(() =>
            PostAsync(database, seed, seed.FirstHalf, new DateOnly(2026, 3, 10), seed.Cash, seed.Revenue, 100m));
    }

    [Fact]
    public async Task Close_WithPriorYearPeriodsUnclosed_IsRejected()
    {
        await using var database = await TestDatabase.CreateAsync(_postgres);
        var seed = await SeedYearWithProfitAsync(database);

        // Un período de 2025 sin cerrar el ejercicio 2025 bloquea cerrar 2026.
        await using (var prior = database.NewContext())
        {
            var december2025 = AccountingPeriod.Create(
                CompanyId, "2025-12", new DateOnly(2025, 12, 1), new DateOnly(2025, 12, 31));
            december2025.Close("tester", DateTimeOffset.UtcNow);
            prior.AccountingPeriods.Add(december2025);
            await prior.SaveChangesAsync();
        }

        await using var context = database.NewContext();
        var ex = await Assert.ThrowsAsync<FiscalYearPriorYearNotClosedException>(() =>
            CloseService(context).CloseAsync(CompanyId, Request(seed), CancellationToken.None));
        Assert.Equal(2025, ex.PriorYear);
    }
}
