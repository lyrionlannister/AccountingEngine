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

    /// <summary>
    /// Edita nombre y numeración. Solo <c>Admin</c>; el código no cambia. Con comprobantes ya registrados
    /// (borrador o contabilizados) la numeración queda fija.
    /// </summary>
    public async Task<VoucherTypeDto> UpdateAsync(
        long companyId, Guid publicId, UpdateVoucherTypeRequest request, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");
        var voucherType = await voucherTypes.FindForUpdateAsync(companyId, publicId, cancellationToken)
            ?? throw new MasterDataNotFoundException(MasterDataKind.VoucherType);
        if (request.NumberingMode != voucherType.NumberingMode
            && await voucherTypes.HasEntriesAsync(companyId, voucherType.Id, cancellationToken))
            throw new MasterDataInUseException(
                $"El tipo de comprobante «{voucherType.Code}» ya tiene comprobantes registrados: su modo de numeración no se puede cambiar.");
        voucherType.Update(request.Name, request.NumberingMode);
        auditTrail.Record(AuditOperation.VoucherTypeUpdated, companyId, request.Actor, voucherType, DateTimeOffset.UtcNow);
        await voucherTypes.SaveAsync(cancellationToken);
        return ToDto(voucherType);
    }

    /// <summary>
    /// Desactiva el tipo: deja de admitir comprobantes nuevos, su historia queda intacta. Solo <c>Admin</c>.
    /// No se desactiva con borradores vivos de este tipo. Idempotente.
    /// </summary>
    public async Task<VoucherTypeDto> DeactivateAsync(long companyId, Guid publicId, string actor, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");
        var voucherType = await voucherTypes.FindForUpdateAsync(companyId, publicId, cancellationToken)
            ?? throw new MasterDataNotFoundException(MasterDataKind.VoucherType);
        if (voucherType.IsActive)
        {
            var drafts = await voucherTypes.CountDraftEntriesAsync(companyId, voucherType.Id, cancellationToken);
            if (drafts > 0)
                throw new MasterDataInUseException(
                    $"El tipo de comprobante «{voucherType.Code}» tiene {drafts} borrador(es) sin contabilizar: contabilízalos o descártalos antes de desactivarlo.");
            voucherType.Deactivate();
            auditTrail.Record(AuditOperation.VoucherTypeDeactivated, companyId, actor, voucherType, DateTimeOffset.UtcNow);
            await voucherTypes.SaveAsync(cancellationToken);
        }
        return ToDto(voucherType);
    }

    /// <summary>Reactiva el tipo de comprobante. Solo <c>Admin</c>. Idempotente.</summary>
    public async Task<VoucherTypeDto> ActivateAsync(long companyId, Guid publicId, string actor, CancellationToken cancellationToken)
    {
        RoleGuard.Require(currentCompany.Role, "Admin");
        var voucherType = await voucherTypes.FindForUpdateAsync(companyId, publicId, cancellationToken)
            ?? throw new MasterDataNotFoundException(MasterDataKind.VoucherType);
        if (!voucherType.IsActive)
        {
            voucherType.Activate();
            auditTrail.Record(AuditOperation.VoucherTypeActivated, companyId, actor, voucherType, DateTimeOffset.UtcNow);
            await voucherTypes.SaveAsync(cancellationToken);
        }
        return ToDto(voucherType);
    }

    private static VoucherTypeDto ToDto(Domain.VoucherType v) => new(v.PublicId, v.Code, v.Name, v.NumberingMode.ToString(), v.IsActive);
}
