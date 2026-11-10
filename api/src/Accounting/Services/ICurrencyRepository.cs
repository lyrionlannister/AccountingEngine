using Accounting.Domain;

namespace Accounting.Services;

public interface ICurrencyRepository
{
    Task<Currency?> FindByCodeAsync(string code, CancellationToken cancellationToken);

    Task<IReadOnlyList<Currency>> FindManyByCodeAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken);

    Task<IReadOnlyList<Currency>> FindManyByIdAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken);

    Task<(IReadOnlyList<Currency> Items, int TotalItems)> ListAsync(
        bool? isActive, int page, int pageSize, CancellationToken cancellationToken);
}
