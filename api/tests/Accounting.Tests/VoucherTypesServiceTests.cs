using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Services;

namespace Accounting.Tests;

public class VoucherTypesServiceTests
{
    private const long CompanyId = 1;

    [Fact]
    public async Task ListAsync_MapsNumberingModeAsString()
    {
        var repository = new FakeVoucherTypeRepository();
        repository.VoucherTypes.Add(VoucherType.Create(CompanyId, "GEN", "General", VoucherNumberingMode.Automatic));
        var service = new VoucherTypesService(repository);

        var (items, totalItems) = await service.ListAsync(CompanyId, isActive: null, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(1, totalItems);
        var dto = Assert.Single(items);
        Assert.Equal("GEN", dto.Code);
        Assert.Equal("Automatic", dto.NumberingMode);
    }

    [Fact]
    public async Task GetByPublicIdAsync_WhenNotFound_ReturnsNull()
    {
        var service = new VoucherTypesService(new FakeVoucherTypeRepository());

        var dto = await service.GetByPublicIdAsync(CompanyId, Guid.NewGuid(), CancellationToken.None);

        Assert.Null(dto);
    }
}
