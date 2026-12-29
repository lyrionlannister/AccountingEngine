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

    /// <summary>Cuenta con seguimiento de cambios, para editarla o desactivarla en la misma transacción que su auditoría.</summary>
    Task<Account?> FindForUpdateAsync(long companyId, Guid publicId, CancellationToken cancellationToken);

    /// <summary>Guarda la cuenta editada y su registro de auditoría pendiente.</summary>
    Task SaveAsync(CancellationToken cancellationToken);

    /// <summary>Subcuentas activas directas: una cuenta de agrupación con hijas activas no se desactiva.</summary>
    Task<int> CountActiveChildrenAsync(long companyId, long accountId, CancellationToken cancellationToken);

    /// <summary>Borradores vivos que usan la cuenta: desactivarla los dejaría sin poder contabilizarse.</summary>
    Task<int> CountDraftReferencesAsync(long companyId, long accountId, CancellationToken cancellationToken);

    /// <summary>
    /// Si la cuenta ya tiene historia (líneas de comprobantes no descartados o apertura vigente): con historia
    /// su naturaleza, tipo, agrupación y si admite movimientos quedan fijos.
    /// </summary>
    Task<bool> HasMovementsAsync(long companyId, long accountId, CancellationToken cancellationToken);

    /// <summary>Ids de los ancestros de una cuenta, para rechazar ciclos al cambiar su agrupación.</summary>
    Task<IReadOnlyList<long>> ListAncestorIdsAsync(long companyId, long accountId, CancellationToken cancellationToken);

    /// <summary>
    /// Página de cuentas de la empresa. <paramref name="searchPattern"/> es un patrón ILIKE ya escapado
    /// (código o nombre) o null sin búsqueda; el filtro por empresa va siempre.
    /// </summary>
    Task<(IReadOnlyList<AccountListItem> Items, int TotalItems)> ListAsync(
        long companyId, long? parentAccountId, AccountNature? nature, AccountType? type, bool? isActive,
        string? searchPattern, int page, int pageSize, CancellationToken cancellationToken);
}
