using Accounting.Domain;

namespace Accounting.Services;

public interface IPartyRepository
{
    Task<IReadOnlyList<Party>> FindManyByIdAsync(long companyId, IReadOnlyCollection<long> ids, CancellationToken cancellationToken);

    /// <summary>Persiste un Party nuevo. Código repetido en la empresa → <see cref="MasterDataCodeAlreadyExistsException"/>.</summary>
    Task AddAsync(Party entity, CancellationToken cancellationToken);

    Task<Party?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Party>> FindManyByPublicIdAsync(long companyId, IReadOnlyCollection<Guid> publicIds, CancellationToken cancellationToken);

    /// <summary>Registro con seguimiento de cambios, para editarlo o desactivarlo junto a su auditoría.</summary>
    Task<Party?> FindForUpdateAsync(long companyId, Guid publicId, CancellationToken cancellationToken);

    /// <summary>Guarda el registro editado y su registro de auditoría pendiente.</summary>
    Task SaveAsync(CancellationToken cancellationToken);

    /// <summary>Borradores vivos que usan el tercero: desactivarlo los dejaría sin poder contabilizarse.</summary>
    Task<int> CountDraftReferencesAsync(long companyId, long id, CancellationToken cancellationToken);

    /// <summary>
    /// Página de terceros de la empresa. <paramref name="searchPattern"/> es un patrón ILIKE ya escapado
    /// (código o nombre) o null sin búsqueda; el filtro por empresa va siempre.
    /// </summary>
    Task<(IReadOnlyList<Party> Items, int TotalItems)> ListAsync(
        long companyId, bool? isActive, string? searchPattern, int page, int pageSize, CancellationToken cancellationToken);
}
