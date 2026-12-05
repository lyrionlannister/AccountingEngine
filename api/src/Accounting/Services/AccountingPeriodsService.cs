using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;

namespace Accounting.Services;

public sealed class AccountingPeriodsService(IAccountingPeriodRepository periods)
{
    public async Task<(IReadOnlyList<AccountingPeriodDto> Items, int TotalItems)> ListAsync(
        long companyId, PeriodStatus? status, int page, int pageSize, CancellationToken cancellationToken)
    {
        var (items, totalItems) = await periods.ListAsync(companyId, status, page, pageSize, cancellationToken);
        return (items.Select(ToDto).ToList(), totalItems);
    }

    public async Task<AccountingPeriodDto?> GetByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken)
    {
        var period = await periods.FindByPublicIdAsync(companyId, publicId, cancellationToken);
        return period is null ? null : ToDto(period);
    }

    private static AccountingPeriodDto ToDto(AccountingPeriod p) =>
        new(p.PublicId, p.Name, p.StartDate, p.EndDate, p.Status.ToString(), p.ClosedAt, p.ClosedBy);
}
