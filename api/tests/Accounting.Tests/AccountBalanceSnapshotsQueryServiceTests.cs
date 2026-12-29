using Accounting.Services;

namespace Accounting.Tests;

public class AccountBalanceSnapshotsQueryServiceTests
{
    [Fact]
    public async Task GetSnapshotAsync_WhenNotFound_ReturnsZeroWithNullCalculatedAt()
    {
        var service = new AccountBalanceSnapshotsQueryService(new FakeAccountBalanceSnapshotRepository(), new FakeAccountingPeriodRepository(), new FakeAccountRepository(), new FakeCurrentCompanyContext());

        var dto = await service.GetSnapshotAsync(companyId: 1, periodId: 1, accountId: 1, CancellationToken.None);

        Assert.Equal(0m, dto.DebitTotal);
        Assert.Equal(0m, dto.CreditTotal);
        Assert.Null(dto.CalculatedAt);
        Assert.Equal("MXN", dto.CurrencyCode);
    }
    [Fact]
    public async Task GetSnapshotAsync_ReturnsTheCarriedForwardOpening_OnTheSideOfItsSign()
    {
        var snapshots = new FakeAccountBalanceSnapshotRepository();
        snapshots.OpeningNets[7] = -80m;
        var service = new AccountBalanceSnapshotsQueryService(snapshots, new FakeAccountingPeriodRepository(), new FakeAccountRepository(), new FakeCurrentCompanyContext());

        var dto = await service.GetSnapshotAsync(companyId: 1, periodId: 1, accountId: 7, CancellationToken.None);

        Assert.Equal(0m, dto.OpeningDebit);
        Assert.Equal(80m, dto.OpeningCredit);
    }
}
