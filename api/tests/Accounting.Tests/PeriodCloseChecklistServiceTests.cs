using Accounting.Domain;
using Accounting.Services;

namespace Accounting.Tests;

public class PeriodCloseChecklistServiceTests
{
    private const long CompanyId = 1;

    private static (PeriodCloseChecklistService Service, AccountingPeriod Period, FakePeriodCloseChecklistRepository Data) Setup(
        PeriodCloseChecklistData data, bool closed = false)
    {
        var periods = new FakeAccountingPeriodRepository();
        var period = AccountingPeriod.Create(CompanyId, "2026-01", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31)).WithIds(9);
        if (closed)
            period.Close("closer", DateTimeOffset.UtcNow);
        periods.Periods.Add(period);
        var repository = new FakePeriodCloseChecklistRepository { Data = data };
        return (new PeriodCloseChecklistService(periods, repository), period, repository);
    }

    [Fact]
    public async Task GetAsync_AllClear_CanClose()
    {
        var (service, period, _) = Setup(new PeriodCloseChecklistData([], 0, 0, 0, 0, 0, 0));

        var dto = await service.GetAsync(CompanyId, period.PublicId, CancellationToken.None);

        Assert.NotNull(dto);
        Assert.True(dto.CanClose);
        Assert.All(dto.Items, i => Assert.Equal("Ok", i.Status));
    }

    [Fact]
    public async Task GetAsync_DraftsAndEarlierOpen_Block_InvoicesAndReopensOnlyWarn()
    {
        var (service, period, _) = Setup(new PeriodCloseChecklistData(
            ["2025-12"], DraftEntries: 3, UnbalancedDraftEntries: 1, UnbalancedPostedEntries: 0,
            DraftInvoices: 2, RejectedInvoices: 1, PendingReopenRequests: 1));

        var dto = await service.GetAsync(CompanyId, period.PublicId, CancellationToken.None);

        Assert.NotNull(dto);
        Assert.False(dto.CanClose);
        Assert.Equal("Blocking", dto.Items.Single(i => i.Key == "earlierPeriodsClosed").Status);
        Assert.Equal("Blocking", dto.Items.Single(i => i.Key == "noDraftEntries").Status);
        Assert.Equal(3, dto.Items.Single(i => i.Key == "noDraftEntries").Count);
        Assert.Equal("Warning", dto.Items.Single(i => i.Key == "draftsBalanced").Status);
        Assert.Equal("Warning", dto.Items.Single(i => i.Key == "noDraftInvoices").Status);
        Assert.Equal("Warning", dto.Items.Single(i => i.Key == "noRejectedInvoices").Status);
        Assert.Equal("Warning", dto.Items.Single(i => i.Key == "noPendingReopenRequests").Status);
    }

    [Fact]
    public async Task GetAsync_OnlyWarnings_CanClose()
    {
        var (service, period, _) = Setup(new PeriodCloseChecklistData([], 0, 0, 0, 1, 1, 1));

        var dto = await service.GetAsync(CompanyId, period.PublicId, CancellationToken.None);

        Assert.True(dto!.CanClose);
    }

    [Fact]
    public async Task GetAsync_ClosedPeriod_CannotClose_AndUnknownPeriodReturnsNull()
    {
        var (service, period, _) = Setup(new PeriodCloseChecklistData([], 0, 0, 0, 0, 0, 0), closed: true);

        var dto = await service.GetAsync(CompanyId, period.PublicId, CancellationToken.None);
        Assert.False(dto!.CanClose);
        Assert.Equal("Blocking", dto.Items.Single(i => i.Key == "periodOpen").Status);
        Assert.Null(await service.GetAsync(CompanyId, Guid.NewGuid(), CancellationToken.None));
        Assert.Null(await service.GetAsync(CompanyId + 1, period.PublicId, CancellationToken.None));
    }
}
