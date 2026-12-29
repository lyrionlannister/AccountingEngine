using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Services;

namespace Accounting.Tests;

public class JournalEntryDraftsServiceTests
{
    private const long CompanyId = 1;
    private const long DebitAccountId = 10;
    private const long CreditAccountId = 11;
    private const long VoucherTypeId = 20;
    private const long PeriodId = 30;
    private const long CopId = 1;
    private const long UsdId = 2;

    private sealed class Fixture
    {
        public required JournalEntryDraftsService Service { get; init; }
        public required FakeJournalEntryRepository Entries { get; init; }
        public required FakeAccountingPeriodRepository Periods { get; init; }
        public required FakeVoucherTypeRepository VoucherTypes { get; init; }
        public required FakeAccountRepository Accounts { get; init; }
        public required FakeCostCenterRepository CostCenters { get; init; }
        public required FakePartyRepository Parties { get; init; }
        public required FakeCurrencyRepository Currencies { get; init; }
        public required FakeAuditTrailWriter AuditTrail { get; init; }
        public required AccountingPeriod Period { get; init; }
    }

    private static Fixture CreateFixture(
        string role = "Admin",
        VoucherNumberingMode numberingMode = VoucherNumberingMode.Automatic,
        bool periodClosed = false)
    {
        var entries = new FakeJournalEntryRepository();
        var periods = new FakeAccountingPeriodRepository();
        var voucherTypes = new FakeVoucherTypeRepository();
        var accounts = new FakeAccountRepository();
        var costCenters = new FakeCostCenterRepository();
        var parties = new FakePartyRepository();
        var currencies = new FakeCurrencyRepository();
        currencies.Currencies.Add(Currency.Create("COP", "Peso colombiano", 2).WithIds(CopId));
        currencies.Currencies.Add(Currency.Create("USD", "Dólar estadounidense", 2).WithIds(UsdId));
        var auditTrail = new FakeAuditTrailWriter();

        var period = AccountingPeriod.Create(CompanyId, "2026-01", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31))
            .WithIds(PeriodId);
        if (periodClosed)
            period.Close("closer", DateTimeOffset.UtcNow);
        periods.Periods.Add(period);

        voucherTypes.VoucherTypes.Add(
            VoucherType.Create(CompanyId, "CE", "Comprobante de egreso", numberingMode).WithIds(VoucherTypeId));
        accounts.Accounts.Add(Account.Create(CompanyId, "110505", "Caja general", AccountNature.Debit, AccountType.Asset, null, true)
            .WithIds(DebitAccountId));
        accounts.Accounts.Add(Account.Create(CompanyId, "413595", "Ingresos", AccountNature.Credit, AccountType.Revenue, null, true)
            .WithIds(CreditAccountId));

        return new Fixture
        {
            Service = new JournalEntryDraftsService(
                entries, periods, voucherTypes, accounts, costCenters, parties, currencies, auditTrail,
                new FakeCurrentCompanyContext(CompanyId, role, "CO")),
            Entries = entries,
            Periods = periods,
            VoucherTypes = voucherTypes,
            Accounts = accounts,
            CostCenters = costCenters,
            Parties = parties,
            Currencies = currencies,
            AuditTrail = auditTrail,
            Period = period
        };
    }

    private static SaveJournalEntryDraftRequest BuildDraft(
        decimal debit = 100m,
        decimal credit = 100m,
        string description = "Venta de mercancía",
        string? sourceReference = null,
        long currencyId = CopId) => new(
        CompanyId,
        VoucherTypeId,
        PeriodId,
        EntryDate: new DateOnly(2026, 1, 15),
        description,
        Actor: "tester",
        Lines: new List<JournalEntryLineRequest>
        {
            new(DebitAccountId, null, null, currencyId, debit, 0m),
            new(CreditAccountId, null, null, currencyId, 0m, credit)
        },
        SourceModule: null,
        SourceReference: sourceReference);

    private static async Task<JournalEntry> CreateDraftAsync(Fixture fixture, SaveJournalEntryDraftRequest? request = null)
    {
        await fixture.Service.CreateAsync(request ?? BuildDraft(), CancellationToken.None);
        var entry = fixture.Entries.Entries[^1];
        entry.WithIds(99);
        return entry;
    }

    [Fact]
    public async Task CreateAsync_UnbalancedDraft_SavesWithoutSequenceAndAudits()
    {
        var fixture = CreateFixture();

        var result = await fixture.Service.CreateAsync(BuildDraft(debit: 100m, credit: 40m), CancellationToken.None);

        Assert.Equal("Draft", result.Status);
        Assert.Null(result.SequenceNumber);
        Assert.Null(result.PostedAt);
        var entry = Assert.Single(fixture.Entries.Entries);
        Assert.Equal(JournalEntryStatus.Draft, entry.Status);
        var record = Assert.Single(fixture.AuditTrail.Records);
        Assert.Equal(AuditOperation.JournalEntryDraftCreated, record.Operation);
        Assert.Equal("tester", record.Actor);
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("Accountant")]
    public async Task CreateAsync_AsAdminOrAccountant_Succeeds(string role)
    {
        var fixture = CreateFixture(role: role);

        var result = await fixture.Service.CreateAsync(BuildDraft(), CancellationToken.None);

        Assert.Equal("Draft", result.Status);
    }

    [Fact]
    public async Task CreateAsync_AsViewer_ThrowsInsufficientRoleAndPersistsNothing()
    {
        var fixture = CreateFixture(role: "Viewer");

        await Assert.ThrowsAsync<InsufficientRoleException>(
            () => fixture.Service.CreateAsync(BuildDraft(), CancellationToken.None));
        Assert.Empty(fixture.Entries.Entries);
        Assert.Empty(fixture.AuditTrail.Records);
    }

    [Fact]
    public async Task CreateAsync_InNonBaseCurrency_ThrowsAndPersistsNothing()
    {
        var fixture = CreateFixture();

        var ex = await Assert.ThrowsAsync<CurrencyNotBaseCurrencyException>(
            () => fixture.Service.CreateAsync(BuildDraft(currencyId: UsdId), CancellationToken.None));

        Assert.Equal("USD", ex.CurrencyCode);
        Assert.Equal("COP", ex.BaseCurrencyCode);
        Assert.Empty(fixture.Entries.Entries);
    }

    [Fact]
    public async Task CreateAsync_WithAccountOfAnotherCompany_ThrowsReferenceNotFound()
    {
        var fixture = CreateFixture();
        var request = BuildDraft() with
        {
            Lines = new List<JournalEntryLineRequest>
            {
                new(AccountId: 777, null, null, CopId, 100m, 0m),
                new(CreditAccountId, null, null, CopId, 0m, 100m)
            }
        };

        await Assert.ThrowsAsync<JournalEntryLineReferenceNotFoundException>(
            () => fixture.Service.CreateAsync(request, CancellationToken.None));
        Assert.Empty(fixture.Entries.Entries);
    }

    [Fact]
    public async Task CreateAsync_WhenPeriodClosed_Throws()
    {
        var fixture = CreateFixture(periodClosed: true);

        await Assert.ThrowsAsync<AccountingPeriodClosedException>(
            () => fixture.Service.CreateAsync(BuildDraft(), CancellationToken.None));
        Assert.Empty(fixture.Entries.Entries);
    }

    [Fact]
    public async Task CreateAsync_RetriedWithSameSourceReferenceAndContent_ReturnsSameDraft()
    {
        var fixture = CreateFixture();

        var first = await fixture.Service.CreateAsync(BuildDraft(sourceReference: "REF-1"), CancellationToken.None);
        var second = await fixture.Service.CreateAsync(BuildDraft(sourceReference: "REF-1"), CancellationToken.None);

        Assert.Single(fixture.Entries.Entries);
        Assert.Equal(first.PublicId, second.PublicId);
        Assert.Single(fixture.AuditTrail.Records);
    }

    [Fact]
    public async Task CreateAsync_SameSourceReferenceWithDifferentContent_ThrowsIdempotencyConflict()
    {
        var fixture = CreateFixture();
        await fixture.Service.CreateAsync(BuildDraft(sourceReference: "REF-1"), CancellationToken.None);

        await Assert.ThrowsAsync<JournalEntryIdempotencyConflictException>(
            () => fixture.Service.CreateAsync(BuildDraft(debit: 200m, credit: 200m, sourceReference: "REF-1"), CancellationToken.None));
        Assert.Single(fixture.Entries.Entries);
    }

    [Fact]
    public async Task CreateAsync_WithReservedSourceModule_Throws()
    {
        var fixture = CreateFixture();
        var request = BuildDraft(sourceReference: "2026-COP") with { SourceModule = "CierreEjercicio" };

        await Assert.ThrowsAsync<ReservedSourceModuleException>(
            () => fixture.Service.CreateAsync(request, CancellationToken.None));
        Assert.Empty(fixture.Entries.Entries);
    }

    [Fact]
    public async Task UpdateAsync_ReplacesHeaderAndLinesAndAudits()
    {
        var fixture = CreateFixture();
        var entry = await CreateDraftAsync(fixture, BuildDraft(debit: 100m, credit: 40m));

        var result = await fixture.Service.UpdateAsync(
            new UpdateJournalEntryDraftRequest(CompanyId, entry.Id, BuildDraft(debit: 250m, credit: 250m, description: "Venta corregida")),
            CancellationToken.None);

        Assert.Equal("Draft", result.Status);
        Assert.Equal("Venta corregida", entry.Description);
        Assert.Equal(2, entry.Lines.Count);
        Assert.Equal(250m, entry.Lines[0].DebitAmount);
        Assert.Equal(2, fixture.Entries.LastRemovedDraftLines.Count);
        Assert.Equal(
            [AuditOperation.JournalEntryDraftCreated, AuditOperation.JournalEntryDraftUpdated],
            fixture.AuditTrail.Records.Select(r => r.Operation));
    }

    [Fact]
    public async Task UpdateAsync_WhenAlreadyPosted_ThrowsNotDraft()
    {
        var fixture = CreateFixture();
        var entry = await CreateDraftAsync(fixture);
        await fixture.Service.PostAsync(new PostJournalEntryDraftRequest(CompanyId, entry.Id, "tester"), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<JournalEntryNotDraftException>(
            () => fixture.Service.UpdateAsync(
                new UpdateJournalEntryDraftRequest(CompanyId, entry.Id, BuildDraft()), CancellationToken.None));
        Assert.Equal(JournalEntryStatus.Posted, ex.Status);
    }

    [Fact]
    public async Task PostAsync_BalancedDraft_AssignsSequenceAndAuditsPosted()
    {
        var fixture = CreateFixture();
        var entry = await CreateDraftAsync(fixture);

        var result = await fixture.Service.PostAsync(
            new PostJournalEntryDraftRequest(CompanyId, entry.Id, "tester"), CancellationToken.None);

        Assert.Equal("Posted", result.Status);
        Assert.Equal(1, result.SequenceNumber);
        Assert.NotNull(result.PostedAt);
        Assert.Equal(
            [AuditOperation.JournalEntryDraftCreated, AuditOperation.JournalEntryPosted],
            fixture.AuditTrail.Records.Select(r => r.Operation));
    }

    [Fact]
    public async Task PostAsync_Retried_ReturnsSameEntryWithoutSecondAudit()
    {
        var fixture = CreateFixture();
        var entry = await CreateDraftAsync(fixture);
        var first = await fixture.Service.PostAsync(
            new PostJournalEntryDraftRequest(CompanyId, entry.Id, "tester"), CancellationToken.None);

        var second = await fixture.Service.PostAsync(
            new PostJournalEntryDraftRequest(CompanyId, entry.Id, "tester"), CancellationToken.None);

        Assert.Equal(first.SequenceNumber, second.SequenceNumber);
        Assert.Equal(first.PostedAt, second.PostedAt);
        Assert.Equal(2, fixture.AuditTrail.Records.Count);
    }

    [Fact]
    public async Task PostAsync_UnbalancedDraft_ThrowsAndStaysDraft()
    {
        var fixture = CreateFixture();
        var entry = await CreateDraftAsync(fixture, BuildDraft(debit: 100m, credit: 40m));

        await Assert.ThrowsAsync<JournalEntryNotBalancedException>(
            () => fixture.Service.PostAsync(new PostJournalEntryDraftRequest(CompanyId, entry.Id, "tester"), CancellationToken.None));
        Assert.Equal(JournalEntryStatus.Draft, entry.Status);
        Assert.Null(entry.SequenceNumber);
    }

    [Fact]
    public async Task PostAsync_OneLineDraft_ThrowsTooFewLines()
    {
        var fixture = CreateFixture();
        var oneLine = BuildDraft() with
        {
            Lines = new List<JournalEntryLineRequest> { new(DebitAccountId, null, null, CopId, 100m, 0m) }
        };
        var entry = await CreateDraftAsync(fixture, oneLine);

        await Assert.ThrowsAsync<JournalEntryTooFewLinesException>(
            () => fixture.Service.PostAsync(new PostJournalEntryDraftRequest(CompanyId, entry.Id, "tester"), CancellationToken.None));
        Assert.Equal(JournalEntryStatus.Draft, entry.Status);
    }

    [Fact]
    public async Task PostAsync_AfterPeriodClosed_ThrowsAndStaysDraft()
    {
        var fixture = CreateFixture();
        var entry = await CreateDraftAsync(fixture);
        fixture.Period.Close("closer", DateTimeOffset.UtcNow);

        await Assert.ThrowsAsync<AccountingPeriodClosedException>(
            () => fixture.Service.PostAsync(new PostJournalEntryDraftRequest(CompanyId, entry.Id, "tester"), CancellationToken.None));
        Assert.Equal(JournalEntryStatus.Draft, entry.Status);
    }

    [Fact]
    public async Task PostAsync_AfterAccountDeactivated_ThrowsAndStaysDraft()
    {
        var fixture = CreateFixture();
        var entry = await CreateDraftAsync(fixture);
        fixture.Accounts.Accounts[0].Deactivate();

        await Assert.ThrowsAsync<InactivePostingReferenceException>(
            () => fixture.Service.PostAsync(new PostJournalEntryDraftRequest(CompanyId, entry.Id, "tester"), CancellationToken.None));
        Assert.Equal(JournalEntryStatus.Draft, entry.Status);
    }

    [Fact]
    public async Task PostAsync_ManualNumbering_RequiresAndUsesSequenceNumber()
    {
        var fixture = CreateFixture(numberingMode: VoucherNumberingMode.Manual);
        var entry = await CreateDraftAsync(fixture);

        await Assert.ThrowsAsync<ArgumentException>(
            () => fixture.Service.PostAsync(new PostJournalEntryDraftRequest(CompanyId, entry.Id, "tester"), CancellationToken.None));

        var result = await fixture.Service.PostAsync(
            new PostJournalEntryDraftRequest(CompanyId, entry.Id, "tester", SequenceNumber: 55), CancellationToken.None);
        Assert.Equal(55, result.SequenceNumber);
    }

    [Fact]
    public async Task VoidAsync_Draft_VoidsAndAudits_RetryIsIdempotent()
    {
        var fixture = CreateFixture();
        var entry = await CreateDraftAsync(fixture);

        var result = await fixture.Service.VoidAsync(
            new VoidJournalEntryDraftRequest(CompanyId, entry.Id, "tester"), CancellationToken.None);
        var retry = await fixture.Service.VoidAsync(
            new VoidJournalEntryDraftRequest(CompanyId, entry.Id, "tester"), CancellationToken.None);

        Assert.Equal("Voided", result.Status);
        Assert.Equal("Voided", retry.Status);
        Assert.Equal(
            [AuditOperation.JournalEntryDraftCreated, AuditOperation.JournalEntryDraftVoided],
            fixture.AuditTrail.Records.Select(r => r.Operation));
    }

    [Fact]
    public async Task VoidAsync_WhenPosted_ThrowsNotDraft()
    {
        var fixture = CreateFixture();
        var entry = await CreateDraftAsync(fixture);
        await fixture.Service.PostAsync(new PostJournalEntryDraftRequest(CompanyId, entry.Id, "tester"), CancellationToken.None);

        await Assert.ThrowsAsync<JournalEntryNotDraftException>(
            () => fixture.Service.VoidAsync(new VoidJournalEntryDraftRequest(CompanyId, entry.Id, "tester"), CancellationToken.None));
    }

    [Fact]
    public async Task PostAsync_WhenVoided_ThrowsNotDraft()
    {
        var fixture = CreateFixture();
        var entry = await CreateDraftAsync(fixture);
        await fixture.Service.VoidAsync(new VoidJournalEntryDraftRequest(CompanyId, entry.Id, "tester"), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<JournalEntryNotDraftException>(
            () => fixture.Service.PostAsync(new PostJournalEntryDraftRequest(CompanyId, entry.Id, "tester"), CancellationToken.None));
        Assert.Equal(JournalEntryStatus.Voided, ex.Status);
    }

    [Fact]
    public async Task List_WithDraftStatus_ReturnsOnlyDraftsOfTheCompany()
    {
        var fixture = CreateFixture();
        var draft = await CreateDraftAsync(fixture, BuildDraft(description: "Borrador"));
        var posted = JournalEntry.Create(CompanyId, VoucherTypeId, PeriodId, new DateOnly(2026, 1, 16), "Contabilizado")
            .WithIds(100);
        posted.AddLine(DebitAccountId, null, null, CopId, 100m, 0m);
        posted.AddLine(CreditAccountId, null, null, CopId, 0m, 100m);
        posted.Post(DateTimeOffset.UtcNow, "tester");
        fixture.Entries.Entries.Add(posted);
        var otherCompanyDraft = JournalEntry.Create(2, VoucherTypeId, PeriodId, new DateOnly(2026, 1, 16), "Otra empresa")
            .WithIds(101);
        fixture.Entries.Entries.Add(otherCompanyDraft);

        var query = new JournalEntriesQueryService(
            fixture.Entries, fixture.Periods, fixture.VoucherTypes, fixture.Accounts,
            fixture.CostCenters, fixture.Parties, fixture.Currencies);
        var (items, total) = await query.ListAsync(
            CompanyId, null, null, JournalEntryStatus.Draft, null, null, null, null, 1, 20, CancellationToken.None);

        Assert.Equal(1, total);
        var item = Assert.Single(items);
        Assert.Equal(draft.PublicId, item.PublicId);
        Assert.Equal("Draft", item.Status);
    }
}
