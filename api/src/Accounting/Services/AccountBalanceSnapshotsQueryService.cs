using Accounting.DTOs;
using Accounting.Models;

namespace Accounting.Services;

public sealed class AccountBalanceSnapshotsQueryService(IAccountBalanceSnapshotRepository snapshots)
{
    public async Task<AccountBalanceSnapshotDto> GetSnapshotAsync(
        long companyId, long periodId, long accountId, CancellationToken cancellationToken)
    {
        var snapshot = await snapshots.FindByIdAsync(companyId, periodId, accountId, cancellationToken);
        return snapshot is null
            ? new AccountBalanceSnapshotDto(0m, 0m, null)
            : new AccountBalanceSnapshotDto(snapshot.DebitTotal, snapshot.CreditTotal, snapshot.CalculatedAt);
    }

    public Task<(IReadOnlyList<TrialBalanceLine> Items, int TotalItems)> GetTrialBalanceAsync(
        long companyId, long periodId, int page, int pageSize, CancellationToken cancellationToken) =>
        snapshots.ListTrialBalanceAsync(companyId, periodId, page, pageSize, cancellationToken);
}
