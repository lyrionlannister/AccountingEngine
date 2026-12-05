using Accounting.Services;

namespace Accounting.Tests;

public class AccountBalanceSnapshotsQueryServiceTests
{
    [Fact]
    public async Task GetSnapshotAsync_WhenNotFound_ReturnsZeroWithNullCalculatedAt()
    {
        var service = new AccountBalanceSnapshotsQueryService(new FakeAccountBalanceSnapshotRepository(), new FakeOpeningBalanceRepository());

        var dto = await service.GetSnapshotAsync(companyId: 1, periodId: 1, accountId: 1, CancellationToken.None);

        Assert.Equal(0m, dto.DebitTotal);
        Assert.Equal(0m, dto.CreditTotal);
        Assert.Null(dto.CalculatedAt);
    }
}
