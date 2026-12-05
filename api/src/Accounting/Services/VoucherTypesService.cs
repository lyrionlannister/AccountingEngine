using Accounting.Domain.Enums;
using Accounting.DTOs;
using Shared;

namespace Accounting.Services;

public sealed class VoucherTypesService(IVoucherTypeRepository voucherTypes, IAuditTrailWriter auditTrail, ICurrentCompanyContext currentCompany)
{
    /// <summary>Alta en el catálogo de la empresa. Solo <c>Admin</c>; se audita en la misma transacción.</summary>
    public async Task<VoucherTypeDto> CreateAsync(long companyId, CreateVoucherTypeRequest request, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");

        var entity = Domain.VoucherType.Create(companyId, request.Code.Trim(), request.Name.Trim(), request.NumberingMode);
        auditTrail.Record(AuditOperation.VoucherTypeCreated, companyId, request.Actor, entity, DateTimeOffset.UtcNow);
        await voucherTypes.AddAsync(entity, cancellationToken);

        return ToDto(entity);
    }

    public async Task<(IReadOnlyList<VoucherTypeDto> Items, int TotalItems)> ListAsync(
        long companyId, bool? isActive, int page, int pageSize, CancellationToken cancellationToken)
    {
        var (items, totalItems) = await voucherTypes.ListAsync(companyId, isActive, page, pageSize, cancellationToken);
        return (items.Select(ToDto).ToList(), totalItems);
    }

    public async Task<VoucherTypeDto?> GetByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken)
    {
        var voucherType = await voucherTypes.FindByPublicIdAsync(companyId, publicId, cancellationToken);
        return voucherType is null ? null : ToDto(voucherType);
    }

    private static VoucherTypeDto ToDto(Domain.VoucherType v) => new(v.PublicId, v.Code, v.Name, v.NumberingMode.ToString(), v.IsActive);
}
