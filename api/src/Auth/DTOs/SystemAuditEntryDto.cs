namespace Auth.DTOs;

public sealed record SystemAuditEntryDto(
    Guid PublicId,
    string Type,
    DateTimeOffset OccurredAt,
    long? ActorUserId,
    string? ActorEmail,
    long? SubjectUserId,
    string? SubjectEmail,
    Guid? CompanyPublicId,
    string? CompanyName,
    string? Ip,
    IReadOnlyDictionary<string, string>? Detail);
