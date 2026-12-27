using Accounting.Models;
using Accounting.Persistence;
using Accounting.Services;
using Microsoft.EntityFrameworkCore;
using Shared;

namespace Accounting.Repositories;

public sealed class ExchangeRateRepository : IExchangeRateRepository
{
    private readonly AppDbContext _context;

    public ExchangeRateRepository(AppDbContext context) => _context = context;

    public async Task<(IReadOnlyList<ExchangeRateListItem> Items, int TotalItems)> ListAsync(
        string? fromCurrencyCode, string? toCurrencyCode, DateOnly? effectiveDate,
        int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = _context.ExchangeRates.AsNoTracking()
            .Join(_context.Currencies.AsNoTracking(), rate => rate.FromCurrencyId, currency => currency.Id,
                (rate, currency) => new { rate, FromCode = currency.Code })
            .Join(_context.Currencies.AsNoTracking(), x => x.rate.ToCurrencyId, currency => currency.Id,
                (x, currency) => new { x.rate, x.FromCode, ToCode = currency.Code });

        var from = CurrencyCodes.NormalizeOptional(fromCurrencyCode);
        var to = CurrencyCodes.NormalizeOptional(toCurrencyCode);
        if (from is not null)
            query = query.Where(x => x.FromCode == from);
        if (to is not null)
            query = query.Where(x => x.ToCode == to);
        if (effectiveDate is not null)
            query = query.Where(x => x.rate.EffectiveDate == effectiveDate.Value);

        var totalItems = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(x => x.rate.EffectiveDate)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new ExchangeRateListItem(x.FromCode, x.ToCode, x.rate.Rate, x.rate.EffectiveDate, x.rate.Source))
            .ToListAsync(cancellationToken);

        return (items, totalItems);
    }
}
