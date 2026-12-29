using Accounting.Domain;

namespace Accounting.Services;

public interface IVoucherTypeRepository
{
    Task<VoucherType?> FindByIdAsync(long companyId, long id, CancellationToken cancellationToken);

    /// <summary>Persiste un VoucherType nuevo. Código repetido en la empresa → <see cref="MasterDataCodeAlreadyExistsException"/>.</summary>
    Task AddAsync(VoucherType entity, CancellationToken cancellationToken);

    Task<VoucherType?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken);

    /// <summary>Tipo con seguimiento de cambios, para editarlo o desactivarlo junto a su auditoría.</summary>
    Task<VoucherType?> FindForUpdateAsync(long companyId, Guid publicId, CancellationToken cancellationToken);

    /// <summary>Guarda el tipo editado y su registro de auditoría pendiente.</summary>
    Task SaveAsync(CancellationToken cancellationToken);

    /// <summary>Borradores vivos de este tipo: desactivarlo los dejaría sin poder contabilizarse.</summary>
    Task<int> CountDraftEntriesAsync(long companyId, long voucherTypeId, CancellationToken cancellationToken);

    /// <summary>Si ya hay comprobantes (borrador o contabilizados) de este tipo: su numeración queda fija.</summary>
    Task<bool> HasEntriesAsync(long companyId, long voucherTypeId, CancellationToken cancellationToken);

    Task<(IReadOnlyList<VoucherType> Items, int TotalItems)> ListAsync(
        long companyId, bool? isActive, int page, int pageSize, CancellationToken cancellationToken);
}
