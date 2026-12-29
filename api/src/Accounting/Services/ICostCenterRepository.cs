using Accounting.Domain;

namespace Accounting.Services;

public interface ICostCenterRepository
{
    Task<IReadOnlyList<CostCenter>> FindManyByIdAsync(long companyId, IReadOnlyCollection<long> ids, CancellationToken cancellationToken);

    /// <summary>Persiste un CostCenter nuevo. Código repetido en la empresa → <see cref="MasterDataCodeAlreadyExistsException"/>.</summary>
    Task AddAsync(CostCenter entity, CancellationToken cancellationToken);

    Task<CostCenter?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CostCenter>> FindManyByPublicIdAsync(long companyId, IReadOnlyCollection<Guid> publicIds, CancellationToken cancellationToken);

    /// <summary>Registro con seguimiento de cambios, para editarlo o desactivarlo junto a su auditoría.</summary>
    Task<CostCenter?> FindForUpdateAsync(long companyId, Guid publicId, CancellationToken cancellationToken);

    /// <summary>Guarda el registro editado y su registro de auditoría pendiente.</summary>
    Task SaveAsync(CancellationToken cancellationToken);

    /// <summary>Borradores vivos que usan el centro de costo: desactivarlo los dejaría sin poder contabilizarse.</summary>
    Task<int> CountDraftReferencesAsync(long companyId, long id, CancellationToken cancellationToken);

    Task<(IReadOnlyList<CostCenter> Items, int TotalItems)> ListAsync(
        long companyId, bool? isActive, int page, int pageSize, CancellationToken cancellationToken);
}
