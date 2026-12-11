using System.Data.Common;
using Companies.Domain;

namespace Companies.Services;

public interface IMembershipRepository
{
    Task<Membership?> FindActiveAsync(long userId, long companyId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Membership>> ListActiveByUserAsync(long userId, CancellationToken cancellationToken);

    Task AddAsync(Membership membership, CancellationToken cancellationToken);

    /// <summary>Membresía del usuario en la empresa, activa o revocada (la fila es única por usuario y empresa).</summary>
    Task<Membership?> FindAsync(long userId, long companyId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Membership>> ListActiveByCompanyAsync(long companyId, CancellationToken cancellationToken);

    /// <summary>
    /// Guarda la membresía (nueva o modificada) y, en la misma transacción, lo que haga <paramref name="beforeCommit"/>.
    /// Si otra petición creó la misma membresía a la vez, lanza <see cref="MembershipAlreadyExistsException"/>.
    /// </summary>
    Task SaveAsync(
        Membership membership,
        Func<DbConnection, DbTransaction, CancellationToken, Task> beforeCommit,
        CancellationToken cancellationToken);
}
