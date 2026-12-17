namespace Auth.Domain;

/// <summary>
/// Tombstone de sesión revocada: impide que el espejo de Postgres
/// "resucite" una sesión cuyo logout ya se procesó en Redis.
/// </summary>
public sealed class RevokedSession
{
    public Guid SessionId { get; private set; }
    public long UserId { get; private set; }
    public DateTimeOffset RevokedAt { get; private set; }

    private RevokedSession()
    {
    }

    public static RevokedSession Create(Guid sessionId, long userId, DateTimeOffset revokedAt) =>
        new() { SessionId = sessionId, UserId = userId, RevokedAt = revokedAt };
}
