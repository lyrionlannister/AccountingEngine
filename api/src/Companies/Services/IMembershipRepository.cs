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

    Task UpdateAsync(Membership membership, CancellationToken cancellationToken);
}
