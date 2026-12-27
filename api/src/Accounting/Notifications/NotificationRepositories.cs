using Accounting.Domain.Notifications;
using Accounting.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Accounting.Notifications;

public interface IReminderRepository
{
    Task AddAsync(Reminder reminder, CancellationToken ct);
    Task<Reminder?> FindVisibleAsync(long companyId, long userId, Guid publicId, CancellationToken ct);
    Task<IReadOnlyList<Reminder>> ListVisibleAsync(long companyId, long userId, CancellationToken ct);
    Task<bool> OccurrenceExistsAsync(long companyId, Guid seriesId, DateTimeOffset dueAtUtc, CancellationToken ct);
    Task SaveAsync(CancellationToken ct);
}

public interface IUserNotificationRepository
{
    /// <returns>true si se creó; false si la clave de deduplicación ya existía.</returns>
    Task<bool> AddIfNewAsync(UserNotification notification, CancellationToken ct);
    Task<IReadOnlyList<UserNotification>> ListAsync(long companyId, long userId, int take, CancellationToken ct);
    Task<int> UnreadCountAsync(long companyId, long userId, CancellationToken ct);
    Task<UserNotification?> FindAsync(long companyId, long userId, Guid publicId, CancellationToken ct);
    Task MarkAllReadAsync(long companyId, long userId, DateTimeOffset now, CancellationToken ct);
    Task SaveAsync(CancellationToken ct);
}

public interface INotificationPreferenceRepository
{
    Task<NotificationPreference?> FindAsync(long companyId, long userId, CancellationToken ct);
    Task AddAsync(NotificationPreference preference, CancellationToken ct);
    Task SaveAsync(CancellationToken ct);
}

/// <summary>Reclamo de vencidos para el worker, sin sesión ni empresa activa: una sola instancia avisa.</summary>
public interface IDueReminderClaimer
{
    Task<IReadOnlyList<Reminder>> ClaimDueAsync(DateTimeOffset now, int batchSize, CancellationToken ct);
    Task SaveAsync(CancellationToken ct);
}

public sealed class ReminderRepository(AppDbContext db) : IReminderRepository
{
    public async Task AddAsync(Reminder reminder, CancellationToken ct)
    {
        db.Reminders.Add(reminder);
        await db.SaveChangesAsync(ct);
    }

    public Task<Reminder?> FindVisibleAsync(long companyId, long userId, Guid publicId, CancellationToken ct) =>
        db.Reminders.FirstOrDefaultAsync(r => r.CompanyId == companyId && r.PublicId == publicId
            && (r.OwnerUserId == userId || r.AssignedUserId == userId), ct);

    public async Task<IReadOnlyList<Reminder>> ListVisibleAsync(long companyId, long userId, CancellationToken ct) =>
        await db.Reminders.AsNoTracking()
            .Where(r => r.CompanyId == companyId && (r.OwnerUserId == userId || r.AssignedUserId == userId))
            .OrderBy(r => r.DueAtUtc)
            .Take(500)
            .ToListAsync(ct);

    public Task<bool> OccurrenceExistsAsync(long companyId, Guid seriesId, DateTimeOffset dueAtUtc, CancellationToken ct) =>
        db.Reminders.IgnoreQueryFilters().AnyAsync(
            r => r.CompanyId == companyId && r.SeriesId == seriesId && r.DueAtUtc == dueAtUtc, ct);

    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}

public sealed class UserNotificationRepository(AppDbContext db) : IUserNotificationRepository
{
    public async Task<bool> AddIfNewAsync(UserNotification notification, CancellationToken ct)
    {
        var exists = await db.UserNotifications.IgnoreQueryFilters().AnyAsync(n =>
            n.CompanyId == notification.CompanyId && n.UserId == notification.UserId
            && n.DedupeKey == notification.DedupeKey, ct);
        if (exists) return false;
        db.UserNotifications.Add(notification);
        try { await db.SaveChangesAsync(ct); return true; }
        catch (DbUpdateException) { db.Entry(notification).State = EntityState.Detached; return false; }
    }

    public async Task<IReadOnlyList<UserNotification>> ListAsync(long companyId, long userId, int take, CancellationToken ct) =>
        await db.UserNotifications.AsNoTracking()
            .Where(n => n.CompanyId == companyId && n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt)
            .Take(Math.Clamp(take, 1, 200))
            .ToListAsync(ct);

    public Task<int> UnreadCountAsync(long companyId, long userId, CancellationToken ct) =>
        db.UserNotifications.CountAsync(n => n.CompanyId == companyId && n.UserId == userId && !n.IsRead, ct);

    public Task<UserNotification?> FindAsync(long companyId, long userId, Guid publicId, CancellationToken ct) =>
        db.UserNotifications.FirstOrDefaultAsync(
            n => n.CompanyId == companyId && n.UserId == userId && n.PublicId == publicId, ct);

    public async Task MarkAllReadAsync(long companyId, long userId, DateTimeOffset now, CancellationToken ct)
    {
        var unread = await db.UserNotifications
            .Where(n => n.CompanyId == companyId && n.UserId == userId && !n.IsRead)
            .ToListAsync(ct);
        foreach (var n in unread) n.MarkRead(now);
        await db.SaveChangesAsync(ct);
    }

    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}

public sealed class NotificationPreferenceRepository(AppDbContext db) : INotificationPreferenceRepository
{
    public Task<NotificationPreference?> FindAsync(long companyId, long userId, CancellationToken ct) =>
        db.NotificationPreferences.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.CompanyId == companyId && p.UserId == userId, ct);

    public async Task AddAsync(NotificationPreference preference, CancellationToken ct)
    {
        db.NotificationPreferences.Add(preference);
        await db.SaveChangesAsync(ct);
    }

    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}

public sealed class DueReminderClaimer(AppDbContext db) : IDueReminderClaimer
{
    /// <summary>
    /// FOR UPDATE SKIP LOCKED: si varias réplicas corren el worker, cada vencido lo reclama una sola.
    /// El bloqueo vive en la transacción que el despacho cierra al guardar.
    /// </summary>
    public async Task<IReadOnlyList<Reminder>> ClaimDueAsync(DateTimeOffset now, int batchSize, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
            await db.Database.BeginTransactionAsync(ct);
        return await db.Reminders
            .FromSqlRaw<Reminder>("""
                SELECT * FROM recordatorios
                WHERE estado IN ('Scheduled', 'Snoozed') AND vence_en_utc <= {0}
                ORDER BY vence_en_utc
                LIMIT {1}
                FOR UPDATE SKIP LOCKED
                """, now, Math.Clamp(batchSize, 1, 500))
            .IgnoreQueryFilters()
            .ToListAsync(ct);
    }

    public async Task SaveAsync(CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
        if (db.Database.CurrentTransaction is { } tx) await tx.CommitAsync(ct);
    }
}
