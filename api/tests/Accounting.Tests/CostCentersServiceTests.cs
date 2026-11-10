using Accounting.Domain;
using Accounting.Services;

namespace Accounting.Tests;

public class CostCentersServiceTests
{
    private const long CompanyId = 1;

    [Fact]
    public async Task ListAsync_MapsToDtos()
    {
        var repository = new FakeCostCenterRepository();
        repository.CostCenters.Add(CostCenter.Create(CompanyId, "A100", "Administración"));
        var service = new CostCentersService(repository);

        var (items, totalItems) = await service.ListAsync(CompanyId, isActive: null, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(1, totalItems);
        var dto = Assert.Single(items);
        Assert.Equal("A100", dto.Code);
        Assert.Equal("Administración", dto.Name);
        Assert.True(dto.IsActive);
    }

    [Fact]
    public async Task GetByPublicIdAsync_WhenNotFound_ReturnsNull()
    {
        var service = new CostCentersService(new FakeCostCenterRepository());

        var dto = await service.GetByPublicIdAsync(CompanyId, Guid.NewGuid(), CancellationToken.None);

        Assert.Null(dto);
    }

    [Fact]
    public async Task GetByPublicIdAsync_WhenFound_ReturnsDto()
    {
        var repository = new FakeCostCenterRepository();
        var costCenter = CostCenter.Create(CompanyId, "A100", "Administración");
        repository.CostCenters.Add(costCenter);
        var service = new CostCentersService(repository);

        var dto = await service.GetByPublicIdAsync(CompanyId, costCenter.PublicId, CancellationToken.None);

        Assert.NotNull(dto);
        Assert.Equal("A100", dto!.Code);
    }
}
