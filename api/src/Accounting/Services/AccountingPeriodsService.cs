using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Shared;

namespace Accounting.Services;

public sealed class AccountingPeriodsService(
    IAccountingPeriodRepository periods, IAuditTrailWriter auditTrail, ICurrentCompanyContext currentCompany)
{
    /// <summary>
    /// Alta de un período abierto. Solo <c>Admin</c>. Nombre único y sin solapamiento con otros períodos de la
    /// empresa (P-01), ambos garantizados por la base; se audita en la misma transacción.
    /// </summary>
    public async Task<AccountingPeriodDto> CreateAsync(long companyId, CreateAccountingPeriodRequest request, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");

        var period = AccountingPeriod.Create(companyId, request.Name.Trim(), request.StartDate, request.EndDate);
        auditTrail.Record(AuditOperation.AccountingPeriodCreated, companyId, request.Actor, period, DateTimeOffset.UtcNow);
        await periods.AddAsync(period, cancellationToken);

        return ToDto(period);
    }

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
