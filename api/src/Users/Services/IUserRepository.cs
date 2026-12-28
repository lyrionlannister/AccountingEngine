using Users.Domain;

namespace Users.Services;

public interface IUserRepository
{
    Task<User?> FindByIdAsync(long id, CancellationToken cancellationToken);

    Task<User?> FindByPublicIdAsync(Guid publicId, CancellationToken cancellationToken);

    Task<IReadOnlyList<User>> FindManyByIdAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken);

    Task<User?> FindByEmailAsync(string email, CancellationToken cancellationToken);

    Task<bool> ExistsByEmailAsync(string email, CancellationToken cancellationToken);

    Task AddAsync(User user, CancellationToken cancellationToken);

    Task UpdateAsync(User user, CancellationToken cancellationToken);

    Task AddSecurityTokenAsync(UserSecurityToken token, CancellationToken cancellationToken);

    Task<UserSecurityToken?> FindSecurityTokenByHashAsync(string tokenHash, CancellationToken cancellationToken);

    Task InvalidateSecurityTokensAsync(long userId, string purpose, DateTimeOffset now, CancellationToken cancellationToken);

    Task SaveSecurityTokenAsync(UserSecurityToken token, CancellationToken cancellationToken);

    Task ReplaceRecoveryCodesAsync(long userId, IReadOnlyList<UserRecoveryCode> codes, CancellationToken cancellationToken);

    Task<UserRecoveryCode?> FindUnusedRecoveryCodeAsync(long userId, string codeHash, CancellationToken cancellationToken);

    Task SaveRecoveryCodeAsync(UserRecoveryCode code, CancellationToken cancellationToken);
}
