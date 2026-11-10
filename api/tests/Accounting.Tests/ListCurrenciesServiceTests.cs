using Accounting.Domain;
using Accounting.Services;

namespace Accounting.Tests;

public class ListCurrenciesServiceTests
{
    [Fact]
    public async Task ListAsync_MapsCurrenciesToDtos()
    {
        var repository = new FakeCurrencyRepository();
        repository.Currencies.Add(Currency.Create("USD", "US Dollar", 2));
        var service = new ListCurrenciesService(repository);

        var (items, totalItems) = await service.ListAsync(isActive: null, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(1, totalItems);
        var dto = Assert.Single(items);
        Assert.Equal("USD", dto.Code);
        Assert.Equal("US Dollar", dto.Name);
        Assert.Equal(2, dto.DecimalPlaces);
        Assert.True(dto.IsActive);
    }
}
