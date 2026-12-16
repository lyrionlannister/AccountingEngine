using Companies.Domain;
using Users.DTOs;
using Users.Services;

namespace Companies.Services;

/// <summary>
/// Siembra el primer administrador de plataforma. Nunca promueve una cuenta
/// pre-registrada sin prueba de propiedad: si el correo ya existe, solo se
/// promueve si está verificado Y la contraseña configurada coincide con la
/// de la cuenta. Si no existe, se crea con la contraseña configurada y el
/// correo marcado verificado (la configuración es la prueba de control).
/// Tras el primer arranque deben retirarse PlatformAdmin:Email/Password.
/// </summary>
public sealed class PlatformAdministratorBootstrapService
{
    private readonly IPlatformAdministratorRepository _admins;
    private readonly IUserRepository _users;
    private readonly RegisterUserService _register;
    private readonly FindUserCredentialsService _credentials;

    public PlatformAdministratorBootstrapService(
        IPlatformAdministratorRepository admins,
        IUserRepository users,
        RegisterUserService register,
        FindUserCredentialsService? credentials = null)
    {
        _admins = admins;
        _users = users;
        _register = register;
        _credentials = credentials ?? new FindUserCredentialsService(users);
    }

    public async Task EnsureSeededAsync(string email, string? password, CancellationToken cancellationToken)
    {
        if (await _admins.ExistsAnyAsync(cancellationToken))
            return;

        if (string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException(
                $"No se puede sembrar el primer Platform Administrator ('{email}') sin contraseña. " +
                "Define PlatformAdmin:Password (env var PlatformAdmin__Password).");

        var existing = await _users.FindByEmailAsync(email, cancellationToken);
        long userId;
        if (existing is null)
        {
            var registered = await _register.RegisterAsync(
                new RegisterUserRequest(email, password), cancellationToken,
                emailVerifiedAt: DateTimeOffset.UtcNow);
            userId = registered.Id;
        }
        else
        {
            var verifiedId = existing.IsEmailVerified
                ? await _credentials.VerifyCredentialsAsync(email, password, cancellationToken)
                : null;
            if (verifiedId is null || verifiedId.Value != existing.Id)
                throw new InvalidOperationException(
                    $"El correo del Platform Administrator ('{email}') ya está registrado sin verificar " +
                    "o la contraseña configurada no coincide. No se promueve una cuenta pre-registrada: " +
                    "verifica el correo y usa su contraseña real, o siembra con un correo nuevo.");

            userId = existing.Id;
        }

        await _admins.AddAsync(PlatformAdministrator.Create(userId, DateTimeOffset.UtcNow), cancellationToken);
    }
}
