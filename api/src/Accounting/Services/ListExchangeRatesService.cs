using Accounting.Models;

namespace Accounting.Services;

public sealed class ListExchangeRatesService(IExchangeRateRepository exchangeRates)
{
    public Task<(IReadOnlyList<ExchangeRateListItem> Items, int TotalItems)> ListAsync(
        string? fromCurrencyCode, string? toCurrencyCode, DateOnly? effectiveDate,
        int page, int pageSize, CancellationToken cancellationToken) =>
        exchangeRates.ListAsync(fromCurrencyCode, toCurrencyCode, effectiveDate, page, pageSize, cancellationToken);
}
