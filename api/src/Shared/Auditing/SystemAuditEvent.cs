namespace Shared.Auditing;

/// <summary>
/// Un evento de la auditoría del sistema. Los correos son una foto del momento del evento: si el usuario cambia
/// su correo después, el registro conserva el que tenía. <paramref name="Detail"/> nunca lleva contraseñas ni tokens.
/// </summary>
public sealed record SystemAuditEvent(
    SystemAuditEventType Type,
    long? ActorUserId,
    string? ActorEmail,
    long? SubjectUserId,
    string? SubjectEmail,
    long? CompanyId,
    string? Ip,
    IReadOnlyDictionary<string, string>? Detail = null);
