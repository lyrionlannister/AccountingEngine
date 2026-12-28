using System.Data.Common;
using Companies.Domain;

namespace Companies.Services;

public interface IMembershipRepository
{
    Task<Membership?> FindActiveAsync(long userId, long companyId, CancellationToken cancellationToken);

    /// <summary>La membresía del usuario en la empresa, activa o revocada (hay una sola por el índice único).</summary>
    Task<Membership?> FindByUserAndCompanyAsync(long userId, long companyId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Membership>> ListActiveByUserAsync(long userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Membership>> ListActiveByCompanyAsync(long companyId, CancellationToken cancellationToken);

    Task AddAsync(Membership membership, CancellationToken cancellationToken);

    Task<IReadOnlyList<Membership>> ListByUserAsync(long userId, CancellationToken cancellationToken);

    Task SaveAsync(Membership membership, CancellationToken cancellationToken);

    /// <summary>
    /// Guarda la membresía (nueva o modificada) y, en la misma transacción, lo que haga <paramref name="beforeCommit"/>.
    /// Si otra petición creó la misma membresía a la vez, lanza <see cref="MembershipAlreadyExistsException"/>.
    /// </summary>
    Task SaveAsync(
        Membership membership,
        Func<DbConnection, DbTransaction, CancellationToken, Task> beforeCommit,
        CancellationToken cancellationToken);

    /// <summary>
    /// Cambia una membresía activa de la empresa con la fila de la empresa bloqueada (<c>FOR UPDATE</c>): los
    /// cambios de miembros de una misma empresa se serializan, así que <paramref name="change"/> recibe el número
    /// de admins activos ya confiable. Si <paramref name="change"/> lanza, no se guarda nada.
    /// Sin membresía activa con ese id en la empresa: <see cref="CompanyMemberNotFoundException"/>.
    /// </summary>
    Task<Membership> ChangeUnderCompanyLockAsync(
        long companyId,
        Guid membershipPublicId,
        Action<Membership, int> change,
        Func<DbConnection, DbTransaction, Membership, CancellationToken, Task> beforeCommit,
        CancellationToken cancellationToken);
}
