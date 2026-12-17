namespace Companies.Domain;

/// <summary>
/// Evento de auditoría de seguridad (append-only): login, cambios de
/// membresía/rol, concesión de platform-admin, MFA, recuperación.
/// </summary>
public sealed class SecurityAuditEvent
{
    public long Id { get; private set; }
    public long? CompanyId { get; private set; }
    public long? ActorUserId { get; private set; }
    public long? TargetUserId { get; private set; }
    public string EventType { get; private set; } = string.Empty;
    public string? Ip { get; private set; }
    public string? Details { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }

    private SecurityAuditEvent()
    {
    }

    public static SecurityAuditEvent Create(
        string eventType,
        long? actorUserId,
        long? targetUserId,
        long? companyId,
        string? ip,
        string? details,
        DateTimeOffset occurredAt)
    {
        if (string.IsNullOrWhiteSpace(eventType))
            throw new ArgumentException("EventType is required.", nameof(eventType));

        return new SecurityAuditEvent
        {
            EventType = eventType,
            ActorUserId = actorUserId,
            TargetUserId = targetUserId,
            CompanyId = companyId,
            Ip = ip,
            Details = details is { Length: > 500 } ? details[..500] : details,
            OccurredAt = occurredAt
        };
    }
}
