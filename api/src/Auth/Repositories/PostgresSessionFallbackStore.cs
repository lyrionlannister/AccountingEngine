using Auth.Domain;
using Auth.Persistence;
using Auth.Services;
using Microsoft.EntityFrameworkCore;

namespace Auth.Repositories;

public sealed class PostgresSessionFallbackStore : ISessionStore
{
    private static readonly TimeSpan SlidingWindow = UserSession.SlidingWindow;

    private readonly AuthDbContext _context;

    public PostgresSessionFallbackStore(AuthDbContext context) => _context = context;

    public async Task<UserSession> CreateAsync(long userId, string ip, CancellationToken cancellationToken)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({userId})", cancellationToken);

        var now = DateTimeOffset.UtcNow;

        var existing = await _context.Sessions.Where(s => s.UserId == userId).ToListAsync(cancellationToken);
        var active = existing.Where(s => !s.IsExpiredAt(now, SlidingWindow)).ToList();

        if (active.Count > 0 && active.Any(s => s.Ip != ip))
            throw new SessionConflictException(userId, ip);

        var session = UserSession.Create(userId, ip, now);
        _context.Sessions.Add(session);
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return session;
    }

    public async Task CreateMirrorAsync(UserSession session, CancellationToken cancellationToken)
    {
        if (await IsRevokedAsync(session.SessionId, cancellationToken))
            return;

        var existing = await _context.Sessions.FirstOrDefaultAsync(s => s.SessionId == session.SessionId, cancellationToken);
        if (existing is null)
            _context.Sessions.Add(session);
        else
            existing.Touch(session.LastSeenAt);

        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<UserSession?> FindAsync(long userId, Guid sessionId, CancellationToken cancellationToken)
    {
        if (await IsRevokedAsync(sessionId, cancellationToken))
            return null;

        var session = await _context.Sessions
            .FirstOrDefaultAsync(s => s.SessionId == sessionId && s.UserId == userId, cancellationToken);

        if (session is not null && session.IsExpiredAt(DateTimeOffset.UtcNow, SlidingWindow))
            return null;

        return session;
    }

    public async Task TouchAsync(long userId, Guid sessionId, CancellationToken cancellationToken)
    {
        var session = await FindAsync(userId, sessionId, cancellationToken);
        if (session is null)
            return;

        session.Touch(DateTimeOffset.UtcNow);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task RevokeAsync(long userId, Guid sessionId, CancellationToken cancellationToken)
    {
        await AddTombstoneAsync(userId, sessionId, cancellationToken);

        var session = await _context.Sessions
            .FirstOrDefaultAsync(s => s.SessionId == sessionId && s.UserId == userId, cancellationToken);
        if (session is not null)
            _context.Sessions.Remove(session);

        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task RevokeAllAsync(long userId, CancellationToken cancellationToken)
    {
        var sessions = await _context.Sessions.Where(s => s.UserId == userId).ToListAsync(cancellationToken);
        foreach (var session in sessions)
            await AddTombstoneAsync(userId, session.SessionId, cancellationToken);

        _context.Sessions.RemoveRange(sessions);
        await _context.SaveChangesAsync(cancellationToken);
    }

    private Task<bool> IsRevokedAsync(Guid sessionId, CancellationToken cancellationToken) =>
        _context.RevokedSessions.AnyAsync(r => r.SessionId == sessionId, cancellationToken);

    private async Task AddTombstoneAsync(long userId, Guid sessionId, CancellationToken cancellationToken)
    {
        if (!await IsRevokedAsync(sessionId, cancellationToken))
            _context.RevokedSessions.Add(RevokedSession.Create(sessionId, userId, DateTimeOffset.UtcNow));
    }

    internal async Task<IReadOnlyList<Guid>> ListSessionIdsAsync(long userId, CancellationToken cancellationToken) =>
        await _context.Sessions
            .Where(s => s.UserId == userId)
            .Select(s => s.SessionId)
            .ToListAsync(cancellationToken);
}
