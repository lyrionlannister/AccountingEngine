using Accounting.Services;

namespace Accounting.Tests;

public class JournalEntriesQueryServiceTests
{
    private const long CompanyId = 1;

    private static JournalEntriesQueryService CreateService() => new(
        new FakeJournalEntryRepository(), new FakeAccountingPeriodRepository(), new FakeVoucherTypeRepository(),
        new FakeAccountRepository(), new FakeCostCenterRepository(), new FakePartyRepository(), new FakeCurrencyRepository());

    [Fact]
    public async Task ListAsync_WithUnknownPeriodPublicId_ReturnsEmptyNotError()
    {
        var service = CreateService();

        var (items, totalItems) = await service.ListAsync(
            CompanyId, periodPublicId: Guid.NewGuid(), voucherTypePublicId: null, status: null,
            from: null, to: null, accountPublicId: null, q: null, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(0, totalItems);
        Assert.Empty(items);
    }

    [Fact]
    public async Task GetDetailByPublicIdAsync_WhenNotFound_ReturnsNull()
    {
        var service = CreateService();

        var dto = await service.GetDetailByPublicIdAsync(CompanyId, Guid.NewGuid(), CancellationToken.None);

        Assert.Null(dto);
    }
}
