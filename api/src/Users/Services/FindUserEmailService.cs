namespace Users.Services;

public sealed record ActiveAccount(string Email, bool MfaEnabled);

public sealed class FindUserEmailService
{
    private readonly IUserRepository _users;

    public FindUserEmailService(IUserRepository users) => _users = users;

    public async Task<string?> FindActiveEmailAsync(long userId, CancellationToken cancellationToken) =>
        (await FindActiveAccountAsync(userId, cancellationToken))?.Email;

    public async Task<ActiveAccount?> FindActiveAccountAsync(long userId, CancellationToken cancellationToken)
    {
        var user = await _users.FindByIdAsync(userId, cancellationToken);
        return user is { IsActive: true } ? new ActiveAccount(user.Email, user.IsMfaEnabled) : null;
    }
}
