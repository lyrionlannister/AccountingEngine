using Shared.Auditing;

namespace Auth.Models;

/// <summary>
/// Fila de <c>auditoria_sistema</c>. Insert-only: sin métodos de edición ni <c>UpdatedAt</c>; la base rechaza
/// UPDATE/DELETE/TRUNCATE (trigger + REVOKE al rol de la app). Vive en Models y no en Auth.Domain porque no tiene
/// reglas propias y su tipo de evento lo declara Shared.
/// </summary>
public sealed class SystemAuditRecord
{
    public long Id { get; private set; }
    public Guid PublicId { get; private set; }
    public SystemAuditEventType Type { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
    public long? ActorUserId { get; private set; }
    public string? ActorEmail { get; private set; }
    public long? SubjectUserId { get; private set; }
    public string? SubjectEmail { get; private set; }
    public long? CompanyId { get; private set; }
    public string? Ip { get; private set; }
    public string? DetailJson { get; private set; }

    private SystemAuditRecord()
    {
    }

    public static SystemAuditRecord From(SystemAuditEvent auditEvent, DateTimeOffset occurredAt, string? detailJson) => new()
    {
        Type = auditEvent.Type,
        OccurredAt = occurredAt,
        ActorUserId = auditEvent.ActorUserId,
        ActorEmail = auditEvent.ActorEmail,
        SubjectUserId = auditEvent.SubjectUserId,
        SubjectEmail = auditEvent.SubjectEmail,
        CompanyId = auditEvent.CompanyId,
        Ip = auditEvent.Ip,
        DetailJson = detailJson,
    };
}
