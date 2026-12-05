using Accounting.DTOs;

namespace Accounting.Services;

public sealed class CostCentersService(ICostCenterRepository costCenters)
{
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
