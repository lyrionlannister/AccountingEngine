using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Models;
using Accounting.Services;

namespace Accounting.Tests;

public class CloseFiscalYearServiceTests
{
    private const long CompanyId = 1;
    private const int Year = 2026;

    private sealed class Setup
    {
        public required CloseFiscalYearService Service { get; init; }
        public required FakeFiscalYearClosingRepository Closings { get; init; }
        public required FakeAuditTrailWriter AuditTrail { get; init; }
        public required Account Retained { get; init; }
        public required Account Revenue { get; init; }
        public required Account Expense { get; init; }
        public required Account Liability { get; init; }
        public required VoucherType Automatic { get; init; }
        public required VoucherType Manual { get; init; }
        public required AccountingPeriod FirstHalf { get; init; }
        public required AccountingPeriod SecondHalf { get; init; }

        public CloseFiscalYearRequest Request(Guid? account = null, Guid? voucherType = null) =>
            new(Year, account ?? Retained.PublicId, voucherType ?? Automatic.PublicId, "luis");

        public void WithState(bool alreadyClosed = false, IReadOnlySet<long>? drafts = null, params ProfitAndLossBalance[] balances) =>
            Closings.State = new FiscalYearState([FirstHalf, SecondHalf], drafts ?? new HashSet<long>(), alreadyClosed, balances);
    }

    private static Setup Build(string role = "Admin", bool closeFirstHalf = true)
    {
        var accounts = new FakeAccountRepository();
        var retained = Account.Create(CompanyId, "3605", "Utilidad acumulada", AccountNature.Credit, AccountType.Equity, null, true).WithIds(36);
        var revenue = Account.Create(CompanyId, "4105", "Ventas", AccountNature.Credit, AccountType.Revenue, null, true).WithIds(41);
        var expense = Account.Create(CompanyId, "5105", "Gastos", AccountNature.Debit, AccountType.Expense, null, true).WithIds(51);
        var liability = Account.Create(CompanyId, "2105", "Proveedores", AccountNature.Credit, AccountType.Liability, null, true).WithIds(21);
        accounts.Accounts.AddRange([retained, revenue, expense, liability]);

        var voucherTypes = new FakeVoucherTypeRepository();
        var automatic = VoucherType.Create(CompanyId, "CIE", "Cierre", VoucherNumberingMode.Automatic).WithIds(9);
        var manual = VoucherType.Create(CompanyId, "MAN", "Manual", VoucherNumberingMode.Manual).WithIds(10);
        voucherTypes.VoucherTypes.AddRange([automatic, manual]);

        var firstHalf = AccountingPeriod.Create(CompanyId, "2026-S1", new DateOnly(2026, 1, 1), new DateOnly(2026, 6, 30)).WithIds(11);
        var secondHalf = AccountingPeriod.Create(CompanyId, "2026-S2", new DateOnly(2026, 7, 1), new DateOnly(2026, 12, 31)).WithIds(12);
        if (closeFirstHalf)
            firstHalf.Close("luis", DateTimeOffset.UtcNow);

        var currencies = new FakeCurrencyRepository();
        currencies.Currencies.Add(Currency.Create("MXN", "Peso mexicano", 2).WithIds(1));
        var closings = new FakeFiscalYearClosingRepository();
        var auditTrail = new FakeAuditTrailWriter();
        var setup = new Setup
        {
            Service = new CloseFiscalYearService(closings, accounts, voucherTypes, currencies, auditTrail, new FakeCurrentCompanyContext(CompanyId, role)),
            Closings = closings,
            AuditTrail = auditTrail,
            Retained = retained,
            Revenue = revenue,
            Expense = expense,
            Liability = liability,
            Automatic = automatic,
            Manual = manual,
            FirstHalf = firstHalf,
            SecondHalf = secondHalf
        };
        setup.WithState();
        return setup;
    }

    [Fact]
    public async Task CloseAsync_PostsTheClosingEntryClosesTheLastPeriodAndAuditsEverything()
    {
        var setup = Build();
        setup.WithState(balances:
        [
            new ProfitAndLossBalance(setup.Revenue.Id, 1, "MXN", null, null, -1000m),
            new ProfitAndLossBalance(setup.Expense.Id, 1, "MXN", null, null, 600m)
        ]);

        var dto = await setup.Service.CloseAsync(CompanyId, setup.Request(), CancellationToken.None);

        var plan = setup.Closings.LastPlan!;
        var entry = Assert.Single(plan.Entries);
        Assert.Equal(JournalEntryStatus.Posted, entry.Status);
        Assert.Equal(101, entry.SequenceNumber);
        Assert.Equal(setup.Automatic.Id, entry.VoucherTypeId);
        Assert.Equal(setup.SecondHalf.Id, entry.AccountingPeriodId);
        Assert.Contains(entry.Lines, l => l.AccountId == setup.Retained.Id && l.CreditAmount == 400m);
        Assert.Equal(PeriodStatus.Closed, setup.SecondHalf.Status);
        Assert.Equal(Year, plan.Closing.Year);
        Assert.Equal(setup.Retained.Id, plan.Closing.RetainedEarningsAccountId);
        Assert.Equal(setup.SecondHalf.Id, plan.Closing.AccountingPeriodId);
        Assert.Equal(Year, dto.Year);
        Assert.Equal("3605", dto.RetainedEarningsAccountCode);
        Assert.Equal(setup.SecondHalf.PublicId, dto.AccountingPeriodPublicId);

        Assert.Equal(
            [AuditOperation.JournalEntryPosted, AuditOperation.PeriodClosed, AuditOperation.FiscalYearClosed],
            setup.AuditTrail.Records.Select(r => r.Operation));
    }

    [Fact]
    public async Task CloseAsync_YearWithoutResults_ClosesWithoutEntries()
    {
        var setup = Build();

        await setup.Service.CloseAsync(CompanyId, setup.Request(), CancellationToken.None);

        Assert.Empty(setup.Closings.LastPlan!.Entries);
        Assert.Equal(PeriodStatus.Closed, setup.SecondHalf.Status);
        Assert.Contains(setup.AuditTrail.Records, r => r.Operation == AuditOperation.FiscalYearClosed);
    }

    [Fact]
    public async Task CloseAsync_AlreadyClosedYear_Throws()
    {
        var setup = Build();
        setup.WithState(alreadyClosed: true);

        await Assert.ThrowsAsync<FiscalYearAlreadyClosedException>(() =>
            setup.Service.CloseAsync(CompanyId, setup.Request(), CancellationToken.None));
    }

    [Fact]
    public async Task CloseAsync_WithAnEarlierPeriodStillOpen_ThrowsAndClosesNothing()
    {
        var setup = Build(closeFirstHalf: false);

        var ex = await Assert.ThrowsAsync<FiscalYearHasOpenPeriodsException>(() =>
            setup.Service.CloseAsync(CompanyId, setup.Request(), CancellationToken.None));

        Assert.Equal(["2026-S1"], ex.PeriodNames);
        Assert.Equal(PeriodStatus.Open, setup.SecondHalf.Status);
        Assert.Empty(setup.AuditTrail.Records);
    }

    [Fact]
    public async Task CloseAsync_WhenTheLastPeriodIsClosed_Throws()
    {
        var setup = Build();
        setup.SecondHalf.Close("luis", DateTimeOffset.UtcNow);

        await Assert.ThrowsAsync<FiscalYearClosingPeriodClosedException>(() =>
            setup.Service.CloseAsync(CompanyId, setup.Request(), CancellationToken.None));
    }

    [Fact]
    public async Task CloseAsync_WithoutAPeriodEndingOnDecember31_Throws()
    {
        var setup = Build();
        setup.Closings.State = setup.Closings.State with { Periods = [setup.FirstHalf] };

        await Assert.ThrowsAsync<FiscalYearWithoutClosingPeriodException>(() =>
            setup.Service.CloseAsync(CompanyId, setup.Request(), CancellationToken.None));
    }

    [Fact]
    public async Task CloseAsync_WithAPeriodCrossingTheYear_Throws()
    {
        var setup = Build();
        var crossing = AccountingPeriod.Create(CompanyId, "2026-12/2027-01", new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 31)).WithIds(13);
        setup.Closings.State = setup.Closings.State with { Periods = [setup.FirstHalf, crossing] };

        var ex = await Assert.ThrowsAsync<FiscalYearPeriodCrossesYearException>(() =>
            setup.Service.CloseAsync(CompanyId, setup.Request(), CancellationToken.None));
        Assert.Equal("2026-12/2027-01", ex.PeriodName);
    }

    [Fact]
    public async Task CloseAsync_WithDraftsInTheLastPeriod_Throws()
    {
        var setup = Build();
        setup.WithState(drafts: new HashSet<long> { setup.SecondHalf.Id });

        await Assert.ThrowsAsync<AccountingPeriodHasDraftEntriesException>(() =>
            setup.Service.CloseAsync(CompanyId, setup.Request(), CancellationToken.None));
    }

    [Fact]
    public async Task CloseAsync_RetainedEarningsAccountThatIsNotEquity_Throws()
    {
        var setup = Build();

        await Assert.ThrowsAsync<RetainedEarningsAccountInvalidException>(() =>
            setup.Service.CloseAsync(CompanyId, setup.Request(account: setup.Liability.PublicId), CancellationToken.None));
        Assert.Null(setup.Closings.LastCall);
    }

    [Fact]
    public async Task CloseAsync_UnknownRetainedEarningsAccount_ThrowsReferenceNotFound()
    {
        var setup = Build();

        var ex = await Assert.ThrowsAsync<FiscalYearClosingReferenceNotFoundException>(() =>
            setup.Service.CloseAsync(CompanyId, setup.Request(account: Guid.NewGuid()), CancellationToken.None));
        Assert.Equal(FiscalYearClosingReference.RetainedEarningsAccount, ex.Reference);
    }

    [Fact]
    public async Task CloseAsync_UnknownVoucherType_ThrowsReferenceNotFound()
    {
        var setup = Build();

        var ex = await Assert.ThrowsAsync<FiscalYearClosingReferenceNotFoundException>(() =>
            setup.Service.CloseAsync(CompanyId, setup.Request(voucherType: Guid.NewGuid()), CancellationToken.None));
        Assert.Equal(FiscalYearClosingReference.VoucherType, ex.Reference);
    }

    [Fact]
    public async Task CloseAsync_VoucherTypeWithManualNumbering_Throws()
    {
        var setup = Build();

        await Assert.ThrowsAsync<FiscalYearClosingVoucherTypeNotAutomaticException>(() =>
            setup.Service.CloseAsync(CompanyId, setup.Request(voucherType: setup.Manual.PublicId), CancellationToken.None));
    }

    [Theory]
    [InlineData("Accountant")]
    [InlineData("Viewer")]
    public async Task CloseAsync_WithoutAdminRole_ThrowsInsufficientRole(string role)
    {
        var setup = Build(role);

        await Assert.ThrowsAsync<InsufficientRoleException>(() =>
            setup.Service.CloseAsync(CompanyId, setup.Request(), CancellationToken.None));
        Assert.Null(setup.Closings.LastCall);
    }

    [Fact]
    public async Task CloseAsync_WithPriorYearUnclosed_ThrowsAndClosesNothing()
    {
        var setup = Build();
        setup.Closings.State = setup.Closings.State with { PriorUnclosedYear = Year - 1, HasPriorPeriods = true };

        var ex = await Assert.ThrowsAsync<FiscalYearPriorYearNotClosedException>(() =>
            setup.Service.CloseAsync(CompanyId, setup.Request(), CancellationToken.None));
        Assert.Equal(Year - 1, ex.PriorYear);
        Assert.Equal(PeriodStatus.Open, setup.SecondHalf.Status);
    }

    [Fact]
    public async Task CloseAsync_WithCoverageGap_ThrowsWithTheMissingRange()
    {
        var setup = Build();
        var gapped = AccountingPeriod.Create(CompanyId, "2026-S2", new DateOnly(2026, 8, 1), new DateOnly(2026, 12, 31)).WithIds(13);
        setup.Closings.State = setup.Closings.State with { Periods = [setup.FirstHalf, gapped] };

        var ex = await Assert.ThrowsAsync<FiscalYearPeriodCoverageGapException>(() =>
            setup.Service.CloseAsync(CompanyId, setup.Request(), CancellationToken.None));
        Assert.Equal(new DateOnly(2026, 7, 1), ex.GapStart);
        Assert.Equal(new DateOnly(2026, 7, 31), ex.GapEnd);
    }

    [Fact]
    public async Task CloseAsync_FirstYearStartingMidYear_WithoutPriorPeriods_IsAllowed()
    {
        var setup = Build();
        var secondHalfOnly = AccountingPeriod.Create(
            CompanyId, "2026-S2", new DateOnly(2026, 7, 1), new DateOnly(2026, 12, 31)).WithIds(14);
        setup.Closings.State = setup.Closings.State with { Periods = [secondHalfOnly], HasPriorPeriods = false };

        await setup.Service.CloseAsync(CompanyId, setup.Request(), CancellationToken.None);

        Assert.Equal(PeriodStatus.Closed, secondHalfOnly.Status);
    }

    [Fact]
    public async Task CloseAsync_WithPriorPeriodsButYearNotCoveredFromJanuary_Throws()
    {
        var setup = Build();
        var secondHalfOnly = AccountingPeriod.Create(
            CompanyId, "2026-S2", new DateOnly(2026, 7, 1), new DateOnly(2026, 12, 31)).WithIds(15);
        setup.Closings.State = setup.Closings.State with { Periods = [secondHalfOnly], HasPriorPeriods = true };

        var ex = await Assert.ThrowsAsync<FiscalYearPeriodCoverageGapException>(() =>
            setup.Service.CloseAsync(CompanyId, setup.Request(), CancellationToken.None));
        Assert.Equal(new DateOnly(2026, 1, 1), ex.GapStart);
        Assert.Equal(new DateOnly(2026, 6, 30), ex.GapEnd);
    }

    [Fact]
    public async Task CloseAsync_WithDraftsInAnEarlierClosedPeriod_Throws()
    {
        var setup = Build();
        setup.WithState(drafts: new HashSet<long> { setup.FirstHalf.Id });

        await Assert.ThrowsAsync<AccountingPeriodHasDraftEntriesException>(() =>
            setup.Service.CloseAsync(CompanyId, setup.Request(), CancellationToken.None));
        Assert.Equal(PeriodStatus.Open, setup.SecondHalf.Status);
    }
}
