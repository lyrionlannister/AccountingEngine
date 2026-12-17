using Accounting.Domain;
using Accounting.Persistence;
using Accounting.Services;
using Microsoft.EntityFrameworkCore;
using Shared;

namespace Accounting.Repositories;

public sealed class CurrencyRepository : ICurrencyRepository
{
    private readonly AppDbContext _context;

    public CurrencyRepository(AppDbContext context) => _context = context;

    public Task<Currency?> FindByCodeAsync(string code, CancellationToken cancellationToken)
    {
        var normalized = CurrencyCodes.Normalize(code);
        return _context.Currencies.AsNoTracking().FirstOrDefaultAsync(c => c.Code == normalized, cancellationToken);
    }

    public async Task<IReadOnlyList<Currency>> FindManyByCodeAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken)
    {
        var normalized = codes.Select(CurrencyCodes.Normalize).Distinct().ToList();
        return await _context.Currencies.AsNoTracking().Where(c => normalized.Contains(c.Code)).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Currency>> FindManyByIdAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken) =>
        await _context.Currencies.AsNoTracking().Where(c => ids.Contains(c.Id)).ToListAsync(cancellationToken);

    public async Task<(IReadOnlyList<Currency> Items, int TotalItems)> ListAsync(
        bool? isActive, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = _context.Currencies.AsNoTracking();
        if (isActive is not null)
            query = query.Where(c => c.IsActive == isActive.Value);

        var totalItems = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(c => c.Code)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalItems);
    }
}
