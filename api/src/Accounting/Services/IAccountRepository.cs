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

    /// <summary>
    /// Todas las cuentas de la empresa, sin el filtro de alcance de la empresa activa: la plantilla también se
    /// aplica al crear la empresa, cuando todavía no hay contexto de empresa resuelto.
    /// </summary>
    Task<IReadOnlyList<Account>> FindAllByCompanyAsync(long companyId, CancellationToken cancellationToken);

    /// <summary>
    /// Inserta las cuentas de la plantilla que aún no existan por código (idempotente, también bajo concurrencia
    /// con un bloqueo por empresa) y devuelve las insertadas. <paramref name="onInserted"/> corre antes de
    /// guardar, para auditar solo las que sí entraron, en la misma transacción.
    /// </summary>
    Task<IReadOnlyList<Account>> AddMissingByCodeAsync(
        long companyId, IReadOnlyList<Account> accounts, Action<IReadOnlyList<Account>> onInserted,
        CancellationToken cancellationToken);

    Task<(IReadOnlyList<AccountListItem> Items, int TotalItems)> ListAsync(
        long companyId, long? parentAccountId, AccountNature? nature, AccountType? type, bool? isActive,
        int page, int pageSize, CancellationToken cancellationToken);
}
