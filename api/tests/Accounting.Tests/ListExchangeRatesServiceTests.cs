using Accounting.Models;
using Accounting.Services;

namespace Accounting.Tests;

public class ListExchangeRatesServiceTests
{
    [Fact]
    public async Task ListAsync_ReturnsItemsFromRepository()
    {
        var repository = new FakeExchangeRateRepository();
        repository.Rates.Add(new ExchangeRateListItem("USD", "MXN", 18.5m, new DateOnly(2026, 11, 1), "manual"));
        var service = new ListExchangeRatesService(repository);

        var (items, totalItems) = await service.ListAsync(
            fromCurrencyCode: "USD", toCurrencyCode: "MXN", effectiveDate: null, page: 1, pageSize: 50, CancellationToken.None);

        Assert.Equal(1, totalItems);
        Assert.Equal(18.5m, Assert.Single(items).Rate);
    }

    [Fact]
    public async Task ListAsync_NormalizesCurrencyCodes()
    {
        var repository = new FakeExchangeRateRepository();
        repository.Rates.Add(new ExchangeRateListItem("USD", "MXN", 18.5m, new DateOnly(2026, 11, 1), "manual"));
        var service = new ListExchangeRatesService(repository);

        var (items, totalItems) = await service.ListAsync(
            fromCurrencyCode: " usd ", toCurrencyCode: "mxn", effectiveDate: null, page: 1, pageSize: 50,
            CancellationToken.None);

        Assert.Equal(1, totalItems);
        Assert.Single(items);
    }
}
