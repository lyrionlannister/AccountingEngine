using Accounting.DTOs;

namespace Accounting.Services;

public sealed class ListCurrenciesService(ICurrencyRepository currencies)
{
    public async Task<(IReadOnlyList<CurrencyDto> Items, int TotalItems)> ListAsync(
        bool? isActive, int page, int pageSize, CancellationToken cancellationToken)
    {
        var (items, totalItems) = await currencies.ListAsync(isActive, page, pageSize, cancellationToken);

        var dtos = items
            .Select(c => new CurrencyDto(c.Code, c.Name, c.DecimalPlaces, c.IsActive))
            .ToList();

        return (dtos, totalItems);
    }
}
