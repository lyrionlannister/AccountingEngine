using Accounting.Domain;

namespace Accounting.Services;

public interface ICostCenterRepository
{
    Task<IReadOnlyList<CostCenter>> FindManyByIdAsync(long companyId, IReadOnlyCollection<long> ids, CancellationToken cancellationToken);

    /// <summary>Persiste un CostCenter nuevo. Código repetido en la empresa → <see cref="MasterDataCodeAlreadyExistsException"/>.</summary>
    Task AddAsync(CostCenter entity, CancellationToken cancellationToken);

    Task<CostCenter?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CostCenter>> FindManyByPublicIdAsync(long companyId, IReadOnlyCollection<Guid> publicIds, CancellationToken cancellationToken);

    Task<(IReadOnlyList<CostCenter> Items, int TotalItems)> ListAsync(
        long companyId, bool? isActive, int page, int pageSize, CancellationToken cancellationToken);
}
