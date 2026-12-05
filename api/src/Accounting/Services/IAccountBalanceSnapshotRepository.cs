using Accounting.Domain;
using Accounting.Models;

namespace Accounting.Services;

public interface IAccountBalanceSnapshotRepository
{
    Task<AccountBalanceSnapshot?> FindByIdAsync(long companyId, long accountingPeriodId, long accountId, CancellationToken cancellationToken);

    Task<(IReadOnlyList<TrialBalanceLine> Items, int TotalItems)> ListTrialBalanceAsync(
        long companyId, long accountingPeriodId, int page, int pageSize, CancellationToken cancellationToken);

    Task<TrialBalanceTotals> GetTrialBalanceTotalsAsync(long companyId, long accountingPeriodId, CancellationToken cancellationToken);

    Task<(decimal DebitTotal, decimal CreditTotal)> SumPostedLinesAsync(long companyId, long accountingPeriodId, long accountId, CancellationToken cancellationToken);

    Task AddAsync(AccountBalanceSnapshot snapshot, CancellationToken cancellationToken);

    Task UpdateAsync(AccountBalanceSnapshot snapshot, CancellationToken cancellationToken);
}
