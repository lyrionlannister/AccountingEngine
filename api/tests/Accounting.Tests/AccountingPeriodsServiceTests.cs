using Accounting.Domain;
using Accounting.Services;

namespace Accounting.Tests;

public class AccountingPeriodsServiceTests
{
    private const long CompanyId = 1;

    [Fact]
    public async Task ListAsync_MapsStatusAsString()
    {
        var repository = new FakeAccountingPeriodRepository();
        repository.Periods.Add(AccountingPeriod.Create(CompanyId, "2026-01", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31)));
        var service = new AccountingPeriodsService(repository);

        var (items, totalItems) = await service.ListAsync(CompanyId, status: null, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(1, totalItems);
        var dto = Assert.Single(items);
        Assert.Equal("2026-01", dto.Name);
        Assert.Equal("Open", dto.Status);
        Assert.Null(dto.ClosedAt);
    }

    [Fact]
    public async Task GetByPublicIdAsync_WhenNotFound_ReturnsNull()
    {
        var service = new AccountingPeriodsService(new FakeAccountingPeriodRepository());

        var dto = await service.GetByPublicIdAsync(CompanyId, Guid.NewGuid(), CancellationToken.None);

        Assert.Null(dto);
    }
}
