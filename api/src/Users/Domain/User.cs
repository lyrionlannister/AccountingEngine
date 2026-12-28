using System.Text.RegularExpressions;

namespace Users.Domain;

public sealed class User
{
    private static readonly Regex EmailPattern = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);

    public long Id { get; private set; }
    public Guid PublicId { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public bool IsActive { get; private set; }
    public DateTimeOffset? EmailVerifiedAt { get; private set; }
    public string? MfaSecretProtected { get; private set; }
    public DateTimeOffset? MfaEnabledAt { get; private set; }

    public bool IsEmailVerified => EmailVerifiedAt is not null;
    public bool IsMfaEnabled => MfaEnabledAt is not null && MfaSecretProtected is not null;

    private User()
    {
    }

    public static User Create(string email, string passwordHash, DateTimeOffset? emailVerifiedAt = null)
    {
        if (string.IsNullOrWhiteSpace(passwordHash))
            throw new ArgumentException("PasswordHash is required.", nameof(passwordHash));

        return new User
        {
            Email = NormalizeEmail(email),
            PasswordHash = passwordHash,
            IsActive = true,
            EmailVerifiedAt = emailVerifiedAt
        };
    }

    public void MarkEmailVerified(DateTimeOffset now) => EmailVerifiedAt ??= now;

    public void ChangePasswordHash(string passwordHash)
    {
        if (string.IsNullOrWhiteSpace(passwordHash))
            throw new ArgumentException("PasswordHash is required.", nameof(passwordHash));

        PasswordHash = passwordHash;
    }

    public void EnableMfa(string secretProtected, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(secretProtected))
            throw new ArgumentException("MfaSecretProtected is required.", nameof(secretProtected));

        MfaSecretProtected = secretProtected;
        MfaEnabledAt = now;
    }

    public void SetPendingMfaSecret(string secretProtected)
    {
        if (string.IsNullOrWhiteSpace(secretProtected))
            throw new ArgumentException("MfaSecretProtected is required.", nameof(secretProtected));

        MfaSecretProtected = secretProtected;
        MfaEnabledAt = null;
    }

    public void ConfirmMfa(DateTimeOffset now)
    {
        if (MfaSecretProtected is null)
            throw new InvalidOperationException("No pending MFA secret to confirm.");

        MfaEnabledAt = now;
    }

    public void DisableMfa()
    {
        MfaSecretProtected = null;
        MfaEnabledAt = null;
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;

    private static string NormalizeEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email) || !EmailPattern.IsMatch(email))
            throw new ArgumentException("Email is invalid.", nameof(email));

        return email.Trim().ToLowerInvariant();
    }
}
