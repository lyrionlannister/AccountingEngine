using Accounting.Domain.Enums;
using Accounting.DTOs;
using Shared;

namespace Accounting.Services;

public sealed class CostCentersService(ICostCenterRepository costCenters, IAuditTrailWriter auditTrail, ICurrentCompanyContext currentCompany)
{
    /// <summary>Alta en el catálogo de la empresa. Solo <c>Admin</c>; se audita en la misma transacción.</summary>
    public async Task<CostCenterDto> CreateAsync(long companyId, CreateMasterDataRequest request, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");

        var entity = Domain.CostCenter.Create(companyId, request.Code.Trim(), request.Name.Trim());
        auditTrail.Record(AuditOperation.CostCenterCreated, companyId, request.Actor, entity, DateTimeOffset.UtcNow);
        await costCenters.AddAsync(entity, cancellationToken);

        return ToDto(entity);
    }

    public async Task<(IReadOnlyList<CostCenterDto> Items, int TotalItems)> ListAsync(
        long companyId, bool? isActive, int page, int pageSize, CancellationToken cancellationToken)
    {
        var (items, totalItems) = await costCenters.ListAsync(companyId, isActive, page, pageSize, cancellationToken);
        return (items.Select(ToDto).ToList(), totalItems);
    }

    public async Task<CostCenterDto?> GetByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken)
    {
        var costCenter = await costCenters.FindByPublicIdAsync(companyId, publicId, cancellationToken);
        return costCenter is null ? null : ToDto(costCenter);
    }

    private static CostCenterDto ToDto(Domain.CostCenter c) => new(c.PublicId, c.Code, c.Name, c.IsActive);
}
