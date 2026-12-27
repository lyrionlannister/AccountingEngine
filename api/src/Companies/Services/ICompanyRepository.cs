using Companies.Domain;

namespace Companies.Services;

public interface ICompanyRepository
{
    Task<Company?> FindByIdAsync(long id, CancellationToken cancellationToken);

    Task<Company?> FindByPublicIdAsync(Guid publicId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Company>> FindByIdsAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken);

    Task SaveAsync(Company company, CancellationToken cancellationToken);

    /// <summary>Crea la empresa y la membresía de su creador en una sola transacción.</summary>
    Task<(Company Company, Membership Membership)> AddWithMembershipAsync(
        Company company, Func<long, Membership> createMembership, CancellationToken cancellationToken);
}
