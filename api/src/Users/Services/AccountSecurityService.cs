using Microsoft.Extensions.Configuration;
using Users.Domain;

namespace Users.Services;

/// <summary>
/// Verificación de correo y recuperación de contraseña. Las respuestas hacia
/// afuera son neutras (no revelan si la cuenta existe); eso lo garantiza el
/// controlador devolviendo siempre el mismo 202.
/// </summary>
public sealed class AccountSecurityService
{
    private static readonly TimeSpan VerificationLifetime = TimeSpan.FromHours(24);
    private static readonly TimeSpan ResetLifetime = TimeSpan.FromMinutes(30);

    private readonly IUserRepository _users;
    private readonly SecurityTokenService _tokens;
    private readonly IEmailSender _email;
    private readonly string _publicBaseUrl;

    public AccountSecurityService(
        IUserRepository users, SecurityTokenService tokens, IEmailSender email, IConfiguration configuration)
    {
        _users = users;
        _tokens = tokens;
        _email = email;
        _publicBaseUrl = (configuration["App:PublicBaseUrl"] ?? "http://localhost:8080").TrimEnd('/');
    }

    public async Task SendEmailVerificationAsync(long userId, string email, CancellationToken cancellationToken)
    {
        var token = await _tokens.IssueAsync(
            userId, UserSecurityToken.EmailVerificationPurpose, VerificationLifetime, cancellationToken);
        await _email.SendAsync(
            email,
            "Verifica tu correo en EsQuadra",
            $"Confirma tu cuenta abriendo este enlace (válido 24 horas): {_publicBaseUrl}/verificar-correo?token={token}",
            cancellationToken);
    }

    /// <returns>El userId verificado, o null si el token no vale.</returns>
    public async Task<long?> VerifyEmailAsync(string token, CancellationToken cancellationToken)
    {
        var userId = await _tokens.ConsumeAsync(token, UserSecurityToken.EmailVerificationPurpose, cancellationToken);
        if (userId is null)
            return null;

        var user = await _users.FindByIdAsync(userId.Value, cancellationToken);
        if (user is null)
            return null;

        user.MarkEmailVerified(DateTimeOffset.UtcNow);
        await _users.UpdateAsync(user, cancellationToken);
        return user.Id;
    }

    public async Task ResendEmailVerificationAsync(string email, CancellationToken cancellationToken)
    {
        var user = await _users.FindByEmailAsync(email, cancellationToken);
        if (user is null || !user.IsActive || user.IsEmailVerified)
            return;

        await SendEmailVerificationAsync(user.Id, user.Email, cancellationToken);
    }

    public async Task RequestPasswordResetAsync(string email, CancellationToken cancellationToken)
    {
        var user = await _users.FindByEmailAsync(email, cancellationToken);
        if (user is null || !user.IsActive)
            return;

        var token = await _tokens.IssueAsync(
            user.Id, UserSecurityToken.PasswordResetPurpose, ResetLifetime, cancellationToken);
        await _email.SendAsync(
            user.Email,
            "Recupera tu contraseña de EsQuadra",
            $"Restablece tu contraseña abriendo este enlace (válido 30 minutos): {_publicBaseUrl}/restablecer-contrasena?token={token}\n" +
            "Si no pediste esto, ignora el correo: tu contraseña no cambia.",
            cancellationToken);
    }

    /// <returns>El userId si se restableció (para revocar sus sesiones); null si el token no vale.</returns>
    public async Task<long?> ResetPasswordAsync(string token, string newPassword, CancellationToken cancellationToken)
    {
        var peekedUserId = await _tokens.PeekAsync(token, UserSecurityToken.PasswordResetPurpose, cancellationToken);
        if (peekedUserId is null)
            return null;

        var user = await _users.FindByIdAsync(peekedUserId.Value, cancellationToken);
        if (user is null)
            return null;

        PasswordPolicy.Validate(newPassword, user.Email);

        var userId = await _tokens.ConsumeAsync(token, UserSecurityToken.PasswordResetPurpose, cancellationToken);
        if (userId is null)
            return null;
        user.ChangePasswordHash(PasswordHasher.Hash(newPassword));
        // Quien controla el correo prueba identidad: queda verificado.
        user.MarkEmailVerified(DateTimeOffset.UtcNow);
        await _users.UpdateAsync(user, cancellationToken);
        return user.Id;
    }
}
