using Accounting.Domain;

namespace Accounting.Tests;

public class FiscalYearClosingEntriesTests
{
    private const long Revenue = 40, Expense = 50, OtherExpense = 51, Retained = 36, Mxn = 1, Usd = 3;

    private static IReadOnlyList<JournalEntry> Build(params ProfitAndLossBalance[] balances) =>
        FiscalYearClosingEntries.Build(companyId: 1, year: 2026, voucherTypeId: 9, accountingPeriodId: 12, Retained, balances);

    [Fact]
    public void Build_WithProfit_ZeroesResultsAndCreditsTheProfitToRetainedEarnings()
    {
        var entry = Assert.Single(Build(
            new ProfitAndLossBalance(Revenue, Mxn, "MXN", null, null, -1000m),
            new ProfitAndLossBalance(Expense, Mxn, "MXN", null, null, 600m)));

        Assert.Equal(new DateOnly(2026, 12, 31), entry.EntryDate);
        Assert.Equal(12, entry.AccountingPeriodId);
        Assert.Equal("CierreEjercicio", entry.SourceModule);
        Assert.Equal("2026-MXN", entry.SourceReference);
        Assert.Equal((1000m, 0m), Amounts(entry, Revenue));
        Assert.Equal((0m, 600m), Amounts(entry, Expense));
        Assert.Equal((0m, 400m), Amounts(entry, Retained));
        Assert.Equal(entry.Lines.Sum(l => l.DebitAmount), entry.Lines.Sum(l => l.CreditAmount));
    }

    [Fact]
    public void Build_WithLoss_DebitsTheLossToRetainedEarnings()
    {
        var entry = Assert.Single(Build(
            new ProfitAndLossBalance(Revenue, Mxn, "MXN", null, null, -100m),
            new ProfitAndLossBalance(Expense, Mxn, "MXN", null, null, 250m)));

        Assert.Equal((150m, 0m), Amounts(entry, Retained));
    }

    [Fact]
    public void Build_WhenResultsNetToZero_HasNoRetainedEarningsLine()
    {
        var entry = Assert.Single(Build(
            new ProfitAndLossBalance(Revenue, Mxn, "MXN", null, null, -300m),
            new ProfitAndLossBalance(Expense, Mxn, "MXN", null, null, 300m)));

        Assert.DoesNotContain(entry.Lines, l => l.AccountId == Retained);
        Assert.Equal(2, entry.Lines.Count);
    }

    [Fact]
    public void Build_KeepsCostCenterAndPartyOfEachBalance()
    {
        var entry = Assert.Single(Build(
            new ProfitAndLossBalance(Expense, Mxn, "MXN", 7, null, 100m),
            new ProfitAndLossBalance(Expense, Mxn, "MXN", 8, 20, 50m)));

        Assert.Contains(entry.Lines, l => l.AccountId == Expense && l.CostCenterId == 7 && l.CreditAmount == 100m);
        Assert.Contains(entry.Lines, l => l.AccountId == Expense && l.CostCenterId == 8 && l.PartyId == 20 && l.CreditAmount == 50m);
    }

    [Fact]
    public void Build_WithTwoCurrencies_ProducesOneEntryPerCurrency()
    {
        var entries = Build(
            new ProfitAndLossBalance(Revenue, Usd, "USD", null, null, -10m),
            new ProfitAndLossBalance(Revenue, Mxn, "MXN", null, null, -500m),
            new ProfitAndLossBalance(OtherExpense, Mxn, "MXN", null, null, 0m));

        Assert.Equal(["2026-MXN", "2026-USD"], entries.Select(e => e.SourceReference));
        Assert.All(entries, e => Assert.Single(e.Lines.Select(l => l.CurrencyId).Distinct()));
        Assert.DoesNotContain(entries.SelectMany(e => e.Lines), l => l.AccountId == OtherExpense);
    }

    [Fact]
    public void Build_WithoutResults_ProducesNoEntries() =>
        Assert.Empty(Build(new ProfitAndLossBalance(Revenue, Mxn, "MXN", null, null, 0m)));

    private static (decimal Debit, decimal Credit) Amounts(JournalEntry entry, long accountId)
    {
        var line = entry.Lines.Single(l => l.AccountId == accountId);
        return (line.DebitAmount, line.CreditAmount);
    }
}
