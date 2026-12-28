using Auth.DTOs;
using Companies.Services;
using Users.Services;

namespace Auth.Services;

public sealed class CurrentUserService
{
    private readonly FindUserEmailService _emails;
    private readonly ListMembershipsForUserService _memberships;

    public CurrentUserService(FindUserEmailService emails, ListMembershipsForUserService memberships)
    {
        _emails = emails;
        _memberships = memberships;
    }

    /// <summary>Datos del usuario de la sesión; null si la cuenta ya no existe o está inactiva.</summary>
    public async Task<CurrentUserResult?> FindAsync(long userId, CancellationToken cancellationToken)
    {
        var account = await _emails.FindActiveAccountAsync(userId, cancellationToken);
        if (account is null)
            return null;

        var memberships = await _memberships.ListActiveAsync(userId, cancellationToken);
        return new CurrentUserResult(userId, account.Email, memberships, account.MfaEnabled);
    }
}
