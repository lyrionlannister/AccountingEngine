using Accounting.Domain;
using Accounting.Domain.Enums;

namespace Accounting.Services;

public interface IAccountingPeriodRepository
{
    Task<AccountingPeriod?> FindByIdAsync(long companyId, long id, CancellationToken cancellationToken);

    Task<(IReadOnlyList<AccountingPeriod> Items, int TotalItems)> ListAsync(
        long companyId, PeriodStatus? status, int page, int pageSize, CancellationToken cancellationToken);

    Task<AccountingPeriod?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken);

    Task UpdateAsync(AccountingPeriod period, CancellationToken cancellationToken);

    Task<AccountingPeriod> CloseAsync(long companyId, long accountingPeriodId, Func<AccountingPeriod, CancellationToken, Task> closeAction, CancellationToken cancellationToken);
}
