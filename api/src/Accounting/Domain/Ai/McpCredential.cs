namespace Accounting.Domain.Ai;

/// <summary>
/// Alcance de una credencial MCP externa. Es una lista cerrada a propósito:
/// no existe alcance que ejecute escrituras. <see cref="ReadAndPropose"/>
/// solo suma crear tarjetas de propuesta pendientes de aprobación humana en
/// la app, igual que el chat interno; contabilizar, reversar, cerrar, roles,
/// datos fiscales, pago y borrar no son alcanzables por MCP.
/// </summary>
public enum McpCredentialScope
{
    Read,
    ReadAndPropose
}

/// <summary>
/// Credencial personal para conectar un cliente MCP externo (Claude, Cursor,
/// etc.) a una sola empresa en nombre de un solo usuario. El token en claro
/// se muestra una única vez al crearla; aquí solo vive su hash SHA-256 y un
/// prefijo visible para identificarla en la lista. Es revocable, vence, y su
/// poder real se revalida en cada llamada contra la membresía vigente: si la
/// persona sale de la empresa o le bajan el rol, la credencial pierde ese
/// acceso aunque nadie la revoque. Nunca es una sesión: no sirve para el API
/// general ni para otra empresa.
/// </summary>
public sealed class McpCredential
{
    public long Id { get; private set; }
    public Guid PublicId { get; private set; }
    public long CompanyId { get; private set; }
    public long UserId { get; private set; }
    public string Name { get; private set; } = string.Empty;

    /// <summary>Inicio visible del token (p. ej. <c>esq_mcp_ab12cd34</c>); no autentica nada.</summary>
    public string TokenPrefix { get; private set; } = string.Empty;

    /// <summary>SHA-256 en hexadecimal del token completo. El token en claro nunca se guarda.</summary>
    public string TokenHash { get; private set; } = string.Empty;

    public McpCredentialScope Scope { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public long? RevokedByUserId { get; private set; }
    public DateTimeOffset? LastUsedAt { get; private set; }

    private McpCredential() { }

    public static McpCredential Create(
        long companyId, long userId, string name, string tokenPrefix, string tokenHash,
        McpCredentialScope scope, DateTimeOffset now, DateTimeOffset expiresAt) => new()
        {
            CompanyId = companyId,
            UserId = userId,
            Name = name,
            TokenPrefix = tokenPrefix,
            TokenHash = tokenHash,
            Scope = scope,
            CreatedAt = now,
            ExpiresAt = expiresAt
        };

    public bool BelongsTo(long companyId, long userId) => CompanyId == companyId && UserId == userId;

    /// <summary>Usable solo si no está revocada ni vencida en ese instante.</summary>
    public bool IsUsableAt(DateTimeOffset now) => RevokedAt is null && now < ExpiresAt;

    /// <summary>Revocación inmediata y final; revocar dos veces no cambia la primera fecha ni el autor.</summary>
    public void Revoke(long revokedByUserId, DateTimeOffset now)
    {
        if (RevokedAt is not null) return;
        RevokedAt = now;
        RevokedByUserId = revokedByUserId;
    }
}
