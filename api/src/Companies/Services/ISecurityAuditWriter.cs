namespace Companies.Services;

public interface ISecurityAuditWriter
{
    Task WriteAsync(
        string eventType,
        long? actorUserId,
        long? targetUserId,
        long? companyId,
        string? ip,
        string? details,
        CancellationToken cancellationToken);
}
