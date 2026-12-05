using Accounting.Domain;

namespace Accounting.Services;

public interface IVoucherTypeRepository
{
    Task<VoucherType?> FindByIdAsync(long companyId, long id, CancellationToken cancellationToken);

    /// <summary>Persiste un VoucherType nuevo. Código repetido en la empresa → <see cref="MasterDataCodeAlreadyExistsException"/>.</summary>
    Task AddAsync(VoucherType entity, CancellationToken cancellationToken);

    Task<VoucherType?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken);

    Task<(IReadOnlyList<VoucherType> Items, int TotalItems)> ListAsync(
        long companyId, bool? isActive, int page, int pageSize, CancellationToken cancellationToken);
}
