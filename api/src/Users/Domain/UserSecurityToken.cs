namespace Users.Domain;

/// <summary>Token de un solo uso (verificación de correo / recuperación).
/// Solo se guarda el hash SHA-256; el valor en claro viaja por correo.</summary>
public sealed class UserSecurityToken
{
    public const string EmailVerificationPurpose = "email-verification";
    public const string PasswordResetPurpose = "password-reset";

    public long Id { get; private set; }
    public long UserId { get; private set; }
    public string Purpose { get; private set; } = string.Empty;
    public string TokenHash { get; private set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? UsedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private UserSecurityToken()
    {
    }

    public static UserSecurityToken Create(
        long userId, string purpose, string tokenHash, DateTimeOffset expiresAt, DateTimeOffset now)
    {
        if (userId <= 0)
            throw new ArgumentOutOfRangeException(nameof(userId));
        if (string.IsNullOrWhiteSpace(purpose) || string.IsNullOrWhiteSpace(tokenHash))
            throw new ArgumentException("Purpose and TokenHash are required.");

        return new UserSecurityToken
        {
            UserId = userId,
            Purpose = purpose,
            TokenHash = tokenHash,
            ExpiresAt = expiresAt,
            CreatedAt = now
        };
    }

    public bool IsUsableAt(DateTimeOffset now) => UsedAt is null && ExpiresAt > now;

    public void MarkUsed(DateTimeOffset now) => UsedAt ??= now;
}
