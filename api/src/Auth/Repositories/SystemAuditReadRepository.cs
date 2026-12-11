using Auth.Models;
using Auth.Persistence;
using Auth.Services;
using Microsoft.EntityFrameworkCore;

namespace Auth.Repositories;

public sealed class SystemAuditReadRepository : ISystemAuditReadRepository
{
    private readonly AuthDbContext _context;

    public SystemAuditReadRepository(AuthDbContext context) => _context = context;

    public async Task<(IReadOnlyList<SystemAuditRecord> Items, int TotalItems)> ListAsync(
        SystemAuditVisibility visibility, SystemAuditFilter filter, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = _context.SystemAudit.AsNoTracking();

        if (visibility.CompanyId is { } companyId)
            query = query.Where(e => e.CompanyId == companyId);
        if (visibility.UserId is { } userId)
            query = query.Where(e => e.ActorUserId == userId || e.SubjectUserId == userId);

        if (filter.Type is { } type)
            query = query.Where(e => e.Type == type);
        if (filter.From is { } from)
        {
            var fromInstant = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            query = query.Where(e => e.OccurredAt >= fromInstant);
        }
        if (filter.To is { } to)
        {
            var toExclusive = new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            query = query.Where(e => e.OccurredAt < toExclusive);
        }

        var totalItems = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(e => e.OccurredAt).ThenByDescending(e => e.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalItems);
    }
}
