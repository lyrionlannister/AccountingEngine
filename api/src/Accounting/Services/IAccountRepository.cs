using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Models;

namespace Accounting.Services;

public interface IAccountRepository
{
    Task<IReadOnlyList<Account>> FindManyByIdAsync(long companyId, IReadOnlyCollection<long> ids, CancellationToken cancellationToken);

    /// <summary>Persiste una cuenta nueva. Código repetido en la empresa → <see cref="AccountCodeAlreadyExistsException"/>.</summary>
    Task AddAsync(Account account, CancellationToken cancellationToken);

    Task<Account?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Account>> FindManyByPublicIdAsync(long companyId, IReadOnlyCollection<Guid> publicIds, CancellationToken cancellationToken);

    Task<(IReadOnlyList<AccountListItem> Items, int TotalItems)> ListAsync(
        long companyId, long? parentAccountId, AccountNature? nature, AccountType? type, bool? isActive,
        int page, int pageSize, CancellationToken cancellationToken);
}
