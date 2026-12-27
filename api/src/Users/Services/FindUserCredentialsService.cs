using Microsoft.Extensions.Configuration;

namespace Users.Services;

public sealed class FindUserCredentialsService
{
    private readonly IUserRepository _users;
    private readonly IConfiguration? _configuration;

    public FindUserCredentialsService(IUserRepository users, IConfiguration? configuration = null)
    {
        _users = users;
        _configuration = configuration;
    }

    public async Task<long?> VerifyCredentialsAsync(string email, string password, CancellationToken cancellationToken)
    {
        var user = await _users.FindByEmailAsync(email, cancellationToken);
        if (user is null || !user.IsActive)
        {
            // Mismo costo PBKDF2 que una verificación real: el tiempo de
            // respuesta no revela si la cuenta existe.
            PasswordHasher.Verify(password, PasswordHasher.DummyHash);
            return null;
        }

        if (!PasswordHasher.Verify(password, user.PasswordHash))
            return null;

        if (!user.IsEmailVerified && SecurityOptions.RequireEmailVerification(_configuration))
            throw new EmailNotVerifiedException();

        return user.Id;
    }
}
