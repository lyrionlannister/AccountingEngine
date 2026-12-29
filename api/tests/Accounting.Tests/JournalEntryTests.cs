using Accounting.Domain;
using Accounting.Domain.Enums;

namespace Accounting.Tests;

public class JournalEntryTests
{
    private static JournalEntry CreateBalancedDraft()
    {
        var entry = JournalEntry.Create(1, 1, 1, new DateOnly(2026, 10, 23), "Venta de mercancía");
        entry.AddLine(accountId: 1, costCenterId: null, partyId: null, currencyId: 1, debitAmount: 100m, creditAmount: 0m);
        entry.AddLine(accountId: 2, costCenterId: null, partyId: null, currencyId: 1, debitAmount: 0m, creditAmount: 100m);
        return entry;
    }

    [Fact]
    public void Post_WhenBalanced_Succeeds()
    {
        var entry = CreateBalancedDraft();

        entry.Post(DateTimeOffset.UtcNow, "user-1");

        Assert.Equal(JournalEntryStatus.Posted, entry.Status);
        Assert.NotNull(entry.PostedAt);
        Assert.Equal("user-1", entry.PostedBy);
    }

    [Fact]
    public void Post_WhenUnbalanced_Throws()
    {
        var entry = JournalEntry.Create(1, 1, 1, new DateOnly(2026, 10, 23), "Asiento desbalanceado");
        entry.AddLine(1, null, null, 1, debitAmount: 100m, creditAmount: 0m);
        entry.AddLine(2, null, null, 1, debitAmount: 0m, creditAmount: 50m);

        Assert.Throws<JournalEntryNotBalancedException>(() => entry.Post(DateTimeOffset.UtcNow, "user-1"));
    }

    [Fact]
    public void Post_WithMixedCurrencies_ThrowsEvenIfRawAmountsBalance()
    {
        // 100 USD en el debe contra 100 COP en el haber cuadran si solo se suman los importes brutos.
        var entry = JournalEntry.Create(1, 1, 1, new DateOnly(2026, 10, 23), "Asiento multimoneda");
        entry.AddLine(1, null, null, currencyId: 1, debitAmount: 100m, creditAmount: 0m);
        entry.AddLine(2, null, null, currencyId: 2, debitAmount: 0m, creditAmount: 100m);

        Assert.Throws<JournalEntryMixedCurrenciesException>(() => entry.Post(DateTimeOffset.UtcNow, "user-1"));
        Assert.Equal(JournalEntryStatus.Draft, entry.Status);
    }

    [Fact]
    public void Post_WithFewerThanTwoLines_Throws()
    {
        var entry = JournalEntry.Create(1, 1, 1, new DateOnly(2026, 10, 23), "Asiento incompleto");
        entry.AddLine(1, null, null, 1, debitAmount: 100m, creditAmount: 0m);

        Assert.Throws<JournalEntryTooFewLinesException>(() => entry.Post(DateTimeOffset.UtcNow, "user-1"));
    }

    [Fact]
    public void ReplaceDraftContent_WhenDraft_ReplacesHeaderAndReturnsRemovedLines()
    {
        var entry = CreateBalancedDraft();

        var removed = entry.ReplaceDraftContent(2, 3, new DateOnly(2026, 10, 24), "Venta corregida", "Manual", "REF-9");

        Assert.Equal(2, removed.Count);
        Assert.Empty(entry.Lines);
        Assert.Equal(2, entry.VoucherTypeId);
        Assert.Equal(3, entry.AccountingPeriodId);
        Assert.Equal(new DateOnly(2026, 10, 24), entry.EntryDate);
        Assert.Equal("Venta corregida", entry.Description);
        Assert.Equal("REF-9", entry.SourceReference);

        entry.AddLine(1, null, null, 1, debitAmount: 10m, creditAmount: 0m);
        Assert.Equal(1, entry.Lines[0].LineNumber);
    }

    [Fact]
    public void ReplaceDraftContent_WhenPosted_Throws()
    {
        var entry = CreateBalancedDraft();
        entry.Post(DateTimeOffset.UtcNow, "user-1");

        Assert.Throws<InvalidOperationException>(
            () => entry.ReplaceDraftContent(1, 1, new DateOnly(2026, 10, 24), "Otra"));
    }

    [Fact]
    public void Post_Twice_Throws()
    {
        var entry = CreateBalancedDraft();
        entry.Post(DateTimeOffset.UtcNow, "user-1");

        Assert.Throws<InvalidOperationException>(() => entry.Post(DateTimeOffset.UtcNow, "user-1"));
    }

    [Fact]
    public void AddLine_AfterPosting_Throws()
    {
        var entry = CreateBalancedDraft();
        entry.Post(DateTimeOffset.UtcNow, "user-1");

        Assert.Throws<InvalidOperationException>(() => entry.AddLine(1, null, null, 1, 10m, 0m));
    }

    [Fact]
    public void Void_WhenDraft_Succeeds()
    {
        var entry = CreateBalancedDraft();

        entry.Void();

        Assert.Equal(JournalEntryStatus.Voided, entry.Status);
    }

    [Fact]
    public void Void_WhenPosted_Throws()
    {
        var entry = CreateBalancedDraft();
        entry.Post(DateTimeOffset.UtcNow, "user-1");

        Assert.Throws<InvalidOperationException>(() => entry.Void());
    }

    [Fact]
    public void Reverse_WhenPosted_CreatesNewEntryWithSwappedLinesAndDoesNotMutateOriginal()
    {
        var entry = CreateBalancedDraft();
        entry.Post(DateTimeOffset.UtcNow, "user-1");

        var reversal = entry.Reverse(new DateOnly(2026, 10, 24), "Reversión de venta");

        Assert.Equal(JournalEntryStatus.Draft, reversal.Status);
        Assert.Equal(entry.Id, reversal.ReversalOfEntryId);
        Assert.Equal(entry.Lines[0].CreditAmount, reversal.Lines[0].DebitAmount);
        Assert.Equal(entry.Lines[1].DebitAmount, reversal.Lines[1].CreditAmount);

        Assert.Equal(JournalEntryStatus.Posted, entry.Status);
        Assert.Equal(100m, entry.Lines[0].DebitAmount);
        Assert.Equal(100m, entry.Lines[1].CreditAmount);
    }

    [Fact]
    public void Reverse_WhenDraft_Throws()
    {
        var entry = CreateBalancedDraft();

        Assert.Throws<InvalidOperationException>(() => entry.Reverse(new DateOnly(2026, 10, 24), "Reversión"));
    }
}
