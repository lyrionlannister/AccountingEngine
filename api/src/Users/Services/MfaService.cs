using System.Security.Cryptography;
using Users.Domain;

namespace Users.Services;

public sealed record MfaEnrollment(string Secret, string OtpAuthUri);

/// <summary>Enrolamiento y verificación TOTP + códigos de recuperación.</summary>
public sealed class MfaService
{
    private const int RecoveryCodeCount = 10;

    private readonly IUserRepository _users;
    private readonly MfaSecretProtector _protector;

    public MfaService(IUserRepository users, MfaSecretProtector protector)
    {
        _users = users;
        _protector = protector;
    }

    public async Task<MfaEnrollment> BeginEnrollmentAsync(long userId, CancellationToken cancellationToken)
    {
        var user = await RequireUserAsync(userId, cancellationToken);
        var secret = TotpService.GenerateSecret();
        user.SetPendingMfaSecret(_protector.Protect(secret));
        await _users.UpdateAsync(user, cancellationToken);
        return new MfaEnrollment(secret, TotpService.BuildOtpAuthUri(secret, user.Email));
    }

    /// <returns>Los códigos de recuperación en claro (se muestran una sola vez) o null si el código no vale.</returns>
    public async Task<IReadOnlyList<string>?> ConfirmEnrollmentAsync(
        long userId, string code, CancellationToken cancellationToken)
    {
        var user = await RequireUserAsync(userId, cancellationToken);
        if (user.MfaSecretProtected is null)
            return null;

        var secret = _protector.Unprotect(user.MfaSecretProtected);
        if (!TotpService.Verify(secret, code, DateTimeOffset.UtcNow))
            return null;

        var now = DateTimeOffset.UtcNow;
        user.ConfirmMfa(now);
        await _users.UpdateAsync(user, cancellationToken);

        var plainCodes = Enumerable.Range(0, RecoveryCodeCount).Select(_ => GenerateRecoveryCode()).ToList();
        var stored = plainCodes
            .Select(c => UserRecoveryCode.Create(userId, SecurityTokenService.Hash(NormalizeRecoveryCode(c)), now))
            .ToList();
        await _users.ReplaceRecoveryCodesAsync(userId, stored, cancellationToken);
        return plainCodes;
    }

    public async Task<bool> VerifyCodeAsync(long userId, string code, CancellationToken cancellationToken)
    {
        var user = await _users.FindByIdAsync(userId, cancellationToken);
        if (user is null || !user.IsMfaEnabled)
            return false;

        var secret = _protector.Unprotect(user.MfaSecretProtected!);
        if (TotpService.Verify(secret, code.Trim(), DateTimeOffset.UtcNow))
            return true;

        var recovery = await _users.FindUnusedRecoveryCodeAsync(
            userId, SecurityTokenService.Hash(NormalizeRecoveryCode(code)), cancellationToken);
        if (recovery is null)
            return false;

        recovery.MarkUsed(DateTimeOffset.UtcNow);
        await _users.SaveRecoveryCodeAsync(recovery, cancellationToken);
        return true;
    }

    public async Task DisableAsync(long userId, string code, CancellationToken cancellationToken)
    {
        if (!await VerifyCodeAsync(userId, code, cancellationToken))
            throw new InvalidMfaCodeException();

        var user = await RequireUserAsync(userId, cancellationToken);
        user.DisableMfa();
        await _users.UpdateAsync(user, cancellationToken);
        await _users.ReplaceRecoveryCodesAsync(userId, [], cancellationToken);
    }

    private async Task<User> RequireUserAsync(long userId, CancellationToken cancellationToken) =>
        await _users.FindByIdAsync(userId, cancellationToken)
        ?? throw new InvalidOperationException($"User {userId} not found.");

    private static string GenerateRecoveryCode()
    {
        var raw = TotpService.ToBase32(RandomNumberGenerator.GetBytes(10));
        return $"{raw[..4]}-{raw[4..8]}-{raw[8..12]}-{raw[12..16]}";
    }

    private static string NormalizeRecoveryCode(string code) =>
        code.Trim().Replace("-", string.Empty).ToUpperInvariant();
}
