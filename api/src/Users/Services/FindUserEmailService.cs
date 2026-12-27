namespace Users.Services;

public sealed class FindUserEmailService
{
    private readonly IUserRepository _users;

    public FindUserEmailService(IUserRepository users) => _users = users;

    public async Task<string?> FindActiveEmailAsync(long userId, CancellationToken cancellationToken)
    {
        var user = await _users.FindByIdAsync(userId, cancellationToken);
        return user is { IsActive: true } ? user.Email : null;
    }
}
