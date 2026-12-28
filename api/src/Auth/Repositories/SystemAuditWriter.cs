using System.Data.Common;
using System.Text.Json;
using Auth.Models;
using Auth.Persistence;
using Microsoft.EntityFrameworkCore;
using Shared.Auditing;

namespace Auth.Repositories;

public sealed class SystemAuditWriter : ISystemAuditWriter
{
    private readonly AuthDbContext _context;

    public SystemAuditWriter(AuthDbContext context) => _context = context;

    public async Task WriteAsync(SystemAuditEvent auditEvent, CancellationToken cancellationToken)
    {
        _context.SystemAudit.Add(ToRecord(auditEvent));
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task WriteAsync(
        SystemAuditEvent auditEvent, DbConnection connection, DbTransaction transaction, CancellationToken cancellationToken)
    {
        // Contexto propio sobre la conexión del llamador: el INSERT queda dentro de su transacción.
        var options = new DbContextOptionsBuilder<AuthDbContext>().UseNpgsql(connection).Options;
        await using var context = new AuthDbContext(options);
        await context.Database.UseTransactionAsync(transaction, cancellationToken);

        context.SystemAudit.Add(ToRecord(auditEvent));
        await context.SaveChangesAsync(cancellationToken);
    }

    private static SystemAuditRecord ToRecord(SystemAuditEvent auditEvent) => SystemAuditRecord.From(
        auditEvent,
        DateTimeOffset.UtcNow,
        auditEvent.Detail is { Count: > 0 } detail ? JsonSerializer.Serialize(detail) : null);
}
