using Accounting.Models;

namespace Accounting.Services;

public interface IExchangeRateRepository
{
    Task<(IReadOnlyList<ExchangeRateListItem> Items, int TotalItems)> ListAsync(
        string? fromCurrencyCode, string? toCurrencyCode, DateOnly? effectiveDate,
        int page, int pageSize, CancellationToken cancellationToken);
}
