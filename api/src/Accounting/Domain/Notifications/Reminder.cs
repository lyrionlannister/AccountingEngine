namespace Accounting.Domain.Notifications;

public enum ReminderStatus { Scheduled, Notified, Completed, Snoozed, Cancelled }
public enum ReminderRecurrence { None, Daily, Weekly, Monthly, Yearly }
public enum ReminderSource { Screen, Agent }
public enum NotificationKind { Reminder, ReminderAssigned, ChargeFailed, InvoiceRejected, System }

/// <summary>
/// Recordatorio de un usuario dentro de una empresa. Privado por defecto: lo ven el dueño y, si está
/// asignado, la persona asignada. Ni siquiera Admin ve recordatorios personales ajenos (default
/// reversible documentado). La hora se guarda en UTC con la zona IANA del usuario para recurrencia
/// y horas silenciosas en hora local.
/// </summary>
public sealed class Reminder
{
    public long Id { get; private set; }
    public Guid PublicId { get; private set; }
    public long CompanyId { get; private set; }
    public long OwnerUserId { get; private set; }
    public long? AssignedUserId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string? Detail { get; private set; }
    public DateTimeOffset DueAtUtc { get; private set; }
    public string TimeZoneId { get; private set; } = "UTC";
    public ReminderRecurrence Recurrence { get; private set; }
    public ReminderStatus Status { get; private set; }
    public bool Urgent { get; private set; }
    public ReminderSource Source { get; private set; }
    public Guid SeriesId { get; private set; }
    public DateTimeOffset? NotifiedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Usuario que debe recibir el aviso: el asignado si existe, si no el dueño.</summary>
    public long RecipientUserId => AssignedUserId ?? OwnerUserId;

    private Reminder() { }

    public static Reminder Create(long companyId, long ownerUserId, long? assignedUserId, string title,
        string? detail, DateTimeOffset dueAtUtc, string timeZoneId, ReminderRecurrence recurrence,
        bool urgent, ReminderSource source, DateTimeOffset now, Guid? seriesId = null)
    {
        if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("El título es obligatorio.", nameof(title));
        _ = ResolveTimeZone(timeZoneId);
        return new Reminder
        {
            CompanyId = companyId,
            OwnerUserId = ownerUserId,
            AssignedUserId = assignedUserId,
            Title = title.Trim(),
            Detail = string.IsNullOrWhiteSpace(detail) ? null : detail.Trim(),
            DueAtUtc = dueAtUtc.ToUniversalTime(),
            TimeZoneId = timeZoneId.Trim(),
            Recurrence = recurrence,
            Status = ReminderStatus.Scheduled,
            Urgent = urgent,
            Source = source,
            SeriesId = seriesId ?? Guid.NewGuid(),
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public bool VisibleTo(long userId) => OwnerUserId == userId || AssignedUserId == userId;

    public void Edit(string title, string? detail, DateTimeOffset dueAtUtc, string timeZoneId,
        ReminderRecurrence recurrence, bool urgent, long? assignedUserId, DateTimeOffset now)
    {
        EnsureOpen();
        if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("El título es obligatorio.", nameof(title));
        _ = ResolveTimeZone(timeZoneId);
        Title = title.Trim(); Detail = string.IsNullOrWhiteSpace(detail) ? null : detail.Trim();
        DueAtUtc = dueAtUtc.ToUniversalTime(); TimeZoneId = timeZoneId.Trim();
        Recurrence = recurrence; Urgent = urgent; AssignedUserId = assignedUserId;
        Status = ReminderStatus.Scheduled; NotifiedAt = null; UpdatedAt = now;
    }

    public void Snooze(DateTimeOffset untilUtc, DateTimeOffset now)
    {
        EnsureOpen();
        DueAtUtc = untilUtc.ToUniversalTime(); Status = ReminderStatus.Snoozed; NotifiedAt = null; UpdatedAt = now;
    }

    public void Complete(DateTimeOffset now)
    {
        if (Status == ReminderStatus.Cancelled) throw new InvalidOperationException("El recordatorio está cancelado.");
        Status = ReminderStatus.Completed; CompletedAt = now; UpdatedAt = now;
    }

    public void Cancel(DateTimeOffset now)
    {
        if (Status == ReminderStatus.Completed) throw new InvalidOperationException("El recordatorio ya está completado.");
        Status = ReminderStatus.Cancelled; UpdatedAt = now;
    }

    public void MarkNotified(DateTimeOffset now)
    {
        Status = ReminderStatus.Notified; NotifiedAt = now; UpdatedAt = now;
    }

    /// <summary>Siguiente ocurrencia de la serie en hora local del usuario (mismo reloj, no mismo UTC).</summary>
    public Reminder? NextOccurrence(DateTimeOffset now)
    {
        if (Recurrence == ReminderRecurrence.None) return null;
        var tz = ResolveTimeZone(TimeZoneId);
        var local = TimeZoneInfo.ConvertTime(DueAtUtc, tz).DateTime;
        var nextLocal = Recurrence switch
        {
            ReminderRecurrence.Daily => local.AddDays(1),
            ReminderRecurrence.Weekly => local.AddDays(7),
            ReminderRecurrence.Monthly => local.AddMonths(1),
            ReminderRecurrence.Yearly => local.AddYears(1),
            _ => local
        };
        var nextUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(nextLocal, DateTimeKind.Unspecified), tz), TimeSpan.Zero);
        return Create(CompanyId, OwnerUserId, AssignedUserId, Title, Detail, nextUtc, TimeZoneId,
            Recurrence, Urgent, Source, now, SeriesId);
    }

    private void EnsureOpen()
    {
        if (Status is ReminderStatus.Completed or ReminderStatus.Cancelled)
            throw new InvalidOperationException("El recordatorio ya está cerrado.");
    }

    public static TimeZoneInfo ResolveTimeZone(string timeZoneId)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId.Trim()); }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            throw new ArgumentException($"Zona horaria no válida: '{timeZoneId}'. Usa una zona IANA, por ejemplo America/Bogota.", nameof(timeZoneId));
        }
    }
}

/// <summary>Notificación in-app de un usuario en una empresa. Clave de deduplicación única por empresa.</summary>
public sealed class UserNotification
{
    public long Id { get; private set; }
    public Guid PublicId { get; private set; }
    public long CompanyId { get; private set; }
    public long UserId { get; private set; }
    public NotificationKind Kind { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string? Body { get; private set; }
    public string? Link { get; private set; }
    public string DedupeKey { get; private set; } = string.Empty;
    public bool IsRead { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ReadAt { get; private set; }

    private UserNotification() { }

    public static UserNotification Create(long companyId, long userId, NotificationKind kind, string title,
        string? body, string? link, string dedupeKey, DateTimeOffset now) => new()
        {
            CompanyId = companyId,
            UserId = userId,
            Kind = kind,
            Title = title.Trim(),
            Body = string.IsNullOrWhiteSpace(body) ? null : body.Trim(),
            Link = string.IsNullOrWhiteSpace(link) ? null : link.Trim(),
            DedupeKey = dedupeKey.Trim(),
            CreatedAt = now
        };

    public void MarkRead(DateTimeOffset now)
    {
        if (IsRead) return;
        IsRead = true; ReadAt = now;
    }
}

/// <summary>Preferencias por usuario y empresa: horas silenciosas locales y tipos activos.</summary>
public sealed class NotificationPreference
{
    public long Id { get; private set; }
    public long CompanyId { get; private set; }
    public long UserId { get; private set; }
    public string TimeZoneId { get; private set; } = "UTC";
    public TimeOnly? QuietFrom { get; private set; }
    public TimeOnly? QuietUntil { get; private set; }
    public bool RemindersEnabled { get; private set; } = true;
    public bool SystemEnabled { get; private set; } = true;
    public DateTimeOffset UpdatedAt { get; private set; }

    private NotificationPreference() { }

    public static NotificationPreference Create(long companyId, long userId, string timeZoneId, DateTimeOffset now)
    {
        _ = Reminder.ResolveTimeZone(timeZoneId);
        return new NotificationPreference
        {
            CompanyId = companyId,
            UserId = userId,
            TimeZoneId = timeZoneId.Trim(),
            UpdatedAt = now
        };
    }

    public void Update(string timeZoneId, TimeOnly? quietFrom, TimeOnly? quietUntil,
        bool remindersEnabled, bool systemEnabled, DateTimeOffset now)
    {
        _ = Reminder.ResolveTimeZone(timeZoneId);
        if (quietFrom.HasValue != quietUntil.HasValue)
            throw new ArgumentException("Las horas silenciosas necesitan hora de inicio y de fin.");
        TimeZoneId = timeZoneId.Trim(); QuietFrom = quietFrom; QuietUntil = quietUntil;
        RemindersEnabled = remindersEnabled; SystemEnabled = systemEnabled; UpdatedAt = now;
    }

    public bool IsEnabled(NotificationKind kind) =>
        kind is NotificationKind.Reminder or NotificationKind.ReminderAssigned ? RemindersEnabled : SystemEnabled;

    /// <summary>Si el instante cae en horas silenciosas locales, devuelve cuándo termina el silencio (UTC).</summary>
    public DateTimeOffset? QuietUntilUtc(DateTimeOffset instantUtc)
    {
        if (QuietFrom is not { } from || QuietUntil is not { } until || from == until) return null;
        var tz = Reminder.ResolveTimeZone(TimeZoneId);
        var local = TimeZoneInfo.ConvertTime(instantUtc, tz);
        var time = TimeOnly.FromDateTime(local.DateTime);
        var inQuiet = from < until ? time >= from && time < until : time >= from || time < until;
        if (!inQuiet) return null;
        var endDate = from < until || time < until ? local.Date : local.Date.AddDays(1);
        var endLocal = endDate.Add(until.ToTimeSpan());
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(endLocal, DateTimeKind.Unspecified), tz), TimeSpan.Zero);
    }
}
