using Companies.Domain;
using Companies.Persistence;
using Companies.Services;
using Microsoft.Extensions.Logging;

namespace Companies.Repositories;

public sealed class SecurityAuditWriter : ISecurityAuditWriter
{
    private readonly CompaniesDbContext _context;
    private readonly ILogger<SecurityAuditWriter> _logger;

    public SecurityAuditWriter(CompaniesDbContext context, ILogger<SecurityAuditWriter> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task WriteAsync(
        string eventType,
        long? actorUserId,
        long? targetUserId,
        long? companyId,
        string? ip,
        string? details,
        CancellationToken cancellationToken)
    {
        try
        {
            _context.SecurityAuditEvents.Add(SecurityAuditEvent.Create(
                eventType, actorUserId, targetUserId, companyId, ip, details, DateTimeOffset.UtcNow));
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            // La auditoría no debe tumbar la operación, pero el fallo queda en log.
            _logger.LogError(ex, "No se pudo escribir el evento de seguridad {EventType}", eventType);
        }
    }
}
