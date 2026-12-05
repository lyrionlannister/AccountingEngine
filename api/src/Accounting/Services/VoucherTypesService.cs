using Accounting.DTOs;

namespace Accounting.Services;

public sealed class VoucherTypesService(IVoucherTypeRepository voucherTypes)
{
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
