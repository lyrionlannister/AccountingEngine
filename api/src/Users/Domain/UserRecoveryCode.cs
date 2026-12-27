namespace Users.Domain;

/// <summary>Código de recuperación MFA, guardado solo como hash SHA-256.</summary>
public sealed class UserRecoveryCode
{
    public long Id { get; private set; }
    public long UserId { get; private set; }
    public string CodeHash { get; private set; } = string.Empty;
    public DateTimeOffset? UsedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private UserRecoveryCode()
    {
    }

    public static UserRecoveryCode Create(long userId, string codeHash, DateTimeOffset now)
    {
        if (userId <= 0)
            throw new ArgumentOutOfRangeException(nameof(userId));
        if (string.IsNullOrWhiteSpace(codeHash))
            throw new ArgumentException("CodeHash is required.", nameof(codeHash));

        return new UserRecoveryCode { UserId = userId, CodeHash = codeHash, CreatedAt = now };
    }

    public void MarkUsed(DateTimeOffset now) => UsedAt ??= now;
}
