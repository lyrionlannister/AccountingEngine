using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Services;

namespace Accounting.Tests;

public class ReverseJournalEntryServiceTests
{
    private const long CompanyId = 1;

    [Fact]
    public async Task ReverseAsync_OfAFiscalYearClosingEntry_ThrowsReservedSourceModule()
    {
        var entries = new FakeJournalEntryRepository();
        var closing = JournalEntry.Create(
            CompanyId, voucherTypeId: 9, accountingPeriodId: 12, new DateOnly(2026, 12, 31),
            "Cierre del ejercicio 2026", FiscalYearClosingEntries.SourceModule, "2026-MXN").WithIds(77);
        closing.AddLine(accountId: 41, null, null, currencyId: 1, debitAmount: 100m, creditAmount: 0m);
        closing.AddLine(accountId: 36, null, null, currencyId: 1, debitAmount: 0m, creditAmount: 100m);
        closing.Post(DateTimeOffset.UtcNow, "luis");
        entries.Entries.Add(closing);

        var periods = new FakeAccountingPeriodRepository();
        periods.Periods.Add(AccountingPeriod.Create(
            CompanyId, "2026-S2", new DateOnly(2026, 7, 1), new DateOnly(2026, 12, 31)).WithIds(12));
        var currencies = new FakeCurrencyRepository();
        currencies.Currencies.Add(Currency.Create("MXN", "Peso mexicano", 2).WithIds(1));

        var service = new ReverseJournalEntryService(
            entries, periods, new FakeVoucherTypeRepository(), currencies,
            new FakeAuditTrailWriter(), new FakeCurrentCompanyContext(CompanyId));

        await Assert.ThrowsAsync<ReservedSourceModuleException>(() => service.ReverseAsync(
            new ReverseJournalEntryRequest(CompanyId, closing.Id, new DateOnly(2026, 12, 31), "Reversa", "luis"),
            CancellationToken.None));
        Assert.Single(entries.Entries);
    }
}
