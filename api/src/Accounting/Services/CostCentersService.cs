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

    /// <summary>Renombra el centro de costo. Solo <c>Admin</c>; el código no cambia.</summary>
    public async Task<CostCenterDto> UpdateAsync(
        long companyId, Guid publicId, UpdateMasterDataRequest request, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");
        var costCenter = await costCenters.FindForUpdateAsync(companyId, publicId, cancellationToken)
            ?? throw new MasterDataNotFoundException(MasterDataKind.CostCenter);
        costCenter.Rename(request.Name);
        auditTrail.Record(AuditOperation.CostCenterUpdated, companyId, request.Actor, costCenter, DateTimeOffset.UtcNow);
        await costCenters.SaveAsync(cancellationToken);
        return ToDto(costCenter);
    }

    /// <summary>
    /// Desactiva el centro de costo: deja de admitir movimientos nuevos, su historia queda intacta. Solo <c>Admin</c>.
    /// No se desactiva si borradores vivos lo usan. Idempotente.
    /// </summary>
    public async Task<CostCenterDto> DeactivateAsync(long companyId, Guid publicId, string actor, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");
        var costCenter = await costCenters.FindForUpdateAsync(companyId, publicId, cancellationToken)
            ?? throw new MasterDataNotFoundException(MasterDataKind.CostCenter);
        if (costCenter.IsActive)
        {
            var drafts = await costCenters.CountDraftReferencesAsync(companyId, costCenter.Id, cancellationToken);
            if (drafts > 0)
                throw new MasterDataInUseException(
                    $"El centro de costo «{costCenter.Code}» está en {drafts} línea(s) de borradores sin contabilizar: contabilízalos o descártalos antes de desactivarlo.");
            costCenter.Deactivate();
            auditTrail.Record(AuditOperation.CostCenterDeactivated, companyId, actor, costCenter, DateTimeOffset.UtcNow);
            await costCenters.SaveAsync(cancellationToken);
        }
        return ToDto(costCenter);
    }

    /// <summary>Reactiva el centro de costo. Solo <c>Admin</c>. Idempotente.</summary>
    public async Task<CostCenterDto> ActivateAsync(long companyId, Guid publicId, string actor, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");
        var costCenter = await costCenters.FindForUpdateAsync(companyId, publicId, cancellationToken)
            ?? throw new MasterDataNotFoundException(MasterDataKind.CostCenter);
        if (!costCenter.IsActive)
        {
            costCenter.Activate();
            auditTrail.Record(AuditOperation.CostCenterActivated, companyId, actor, costCenter, DateTimeOffset.UtcNow);
            await costCenters.SaveAsync(cancellationToken);
        }
        return ToDto(costCenter);
    }

    private static CostCenterDto ToDto(Domain.CostCenter c) => new(c.PublicId, c.Code, c.Name, c.IsActive);
}
