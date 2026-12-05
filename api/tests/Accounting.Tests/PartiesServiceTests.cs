using Accounting.Domain;
using Accounting.Services;

namespace Accounting.Tests;

public class PartiesServiceTests
{
    private const long CompanyId = 1;

    [Fact]
    public async Task ListAsync_MapsToDtos()
    {
        var repository = new FakePartyRepository();
        repository.Parties.Add(Party.Create(CompanyId, "C100", "Cliente"));
        var service = new PartiesService(repository);

        var (items, totalItems) = await service.ListAsync(CompanyId, isActive: null, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(1, totalItems);
        Assert.Equal("C100", Assert.Single(items).Code);
    }

    [Fact]
    public async Task GetByPublicIdAsync_WhenNotFound_ReturnsNull()
    {
        var service = new PartiesService(new FakePartyRepository());

        var dto = await service.GetByPublicIdAsync(CompanyId, Guid.NewGuid(), CancellationToken.None);

        Assert.Null(dto);
    }
}
