using Accounting.Domain.Notifications;
using Accounting.Services;
using Microsoft.Extensions.Options;
using Shared;

namespace Accounting.Notifications;

public sealed record ReminderDto(Guid PublicId, string Title, string? Detail, DateTimeOffset DueAtUtc,
    string TimeZoneId, string Recurrence, string Status, bool Urgent, string Source,
    bool IsMine, bool AssignedToMe, bool IsAssigned, Guid SeriesId,
    DateTimeOffset? NotifiedAt, DateTimeOffset? CompletedAt);

public sealed record ReminderInput(string Title, string? Detail, DateTimeOffset DueAtUtc, string TimeZoneId,
    string Recurrence, bool Urgent, Guid? AssignedUserPublicId, bool KeepAssignee = false);

public sealed record NotificationDto(Guid PublicId, string Kind, string Title, string? Body, string? Link,
    bool IsRead, DateTimeOffset CreatedAt);

public sealed record NotificationPreferenceDto(string TimeZoneId, string? QuietFrom, string? QuietUntil,
    bool RemindersEnabled, bool SystemEnabled);

/// <summary>
/// Recordatorios del usuario en la empresa activa. Privados por defecto: dueño y asignado son los
/// únicos que los ven, Admin incluido en la restricción. Asignar a otro exige rol permitido
/// (default Admin/Accountant, parametrizable) y que la persona sea miembro activo.
/// </summary>
public sealed class RemindersService(
    IReminderRepository reminders,
    IEnumerable<INotificationChannel> channels,
    ICurrentCompanyContext currentCompany,
    IOptions<NotificationOptions> options,
    ICompanyMemberDirectory? members = null)
{
    private readonly NotificationOptions _options = options.Value;

    /// <summary>
    /// Crea el recordatorio. El origen es pantalla por defecto; el agente lo
    /// crea solo tras aprobación humana de su tarjeta y queda marcado
    /// <see cref="ReminderSource.Agent"/> para auditar de dónde nació.
    /// </summary>
    public async Task<ReminderDto> CreateAsync(
        ReminderInput input, CancellationToken ct, ReminderSource source = ReminderSource.Screen)
    {
        var assigned = await ValidateAssigneeAsync(input.AssignedUserPublicId, ct);
        var reminder = Reminder.Create(currentCompany.CompanyId, currentCompany.UserId, assigned,
            input.Title, input.Detail, input.DueAtUtc, input.TimeZoneId, ParseRecurrence(input.Recurrence),
            input.Urgent, source, DateTimeOffset.UtcNow);
        await reminders.AddAsync(reminder, ct);
        if (assigned is { } assignee && assignee != currentCompany.UserId)
            await NotifyAssigneeAsync(reminder, assignee, ct);
        return ToDto(reminder);
    }

    public async Task<IReadOnlyList<ReminderDto>> ListAsync(CancellationToken ct)
    {
        var items = await reminders.ListVisibleAsync(currentCompany.CompanyId, currentCompany.UserId, ct);
        return items.Select(ToDto).ToList();
    }

    public async Task<ReminderDto> EditAsync(Guid publicId, ReminderInput input, CancellationToken ct)
    {
        var reminder = await RequireVisibleAsync(publicId, ct);
        var previousAssignee = reminder.AssignedUserId;
        // Editar el texto o la fecha no quita al asignado: un cliente que no lo muestra lo pide conservar.
        var assigned = input.KeepAssignee ? previousAssignee : await ValidateAssigneeAsync(input.AssignedUserPublicId, ct);
        reminder.Edit(input.Title, input.Detail, input.DueAtUtc, input.TimeZoneId,
            ParseRecurrence(input.Recurrence), input.Urgent, assigned, DateTimeOffset.UtcNow);
        await reminders.SaveAsync(ct);
        if (assigned is { } assignee && assignee != currentCompany.UserId && assignee != previousAssignee)
            await NotifyAssigneeAsync(reminder, assignee, ct);
        return ToDto(reminder);
    }

    public async Task<ReminderDto> CompleteAsync(Guid publicId, CancellationToken ct)
    {
        var reminder = await RequireVisibleAsync(publicId, ct);
        reminder.Complete(DateTimeOffset.UtcNow);
        await reminders.SaveAsync(ct);
        return ToDto(reminder);
    }

    public async Task<ReminderDto> CancelAsync(Guid publicId, CancellationToken ct)
    {
        var reminder = await RequireVisibleAsync(publicId, ct);
        reminder.Cancel(DateTimeOffset.UtcNow);
        await reminders.SaveAsync(ct);
        return ToDto(reminder);
    }

    /// <summary>Posponer: 15min, 1h o mañana a la misma hora local del recordatorio.</summary>
    public async Task<ReminderDto> SnoozeAsync(Guid publicId, string option, CancellationToken ct)
    {
        var reminder = await RequireVisibleAsync(publicId, ct);
        var now = DateTimeOffset.UtcNow;
        var until = option.Trim().ToLowerInvariant() switch
        {
            "15min" => now.AddMinutes(15),
            "1h" => now.AddHours(1),
            "tomorrow" => TomorrowSameLocalTime(reminder, now),
            _ => throw new ArgumentException("Opción de posponer no válida: usa 15min, 1h o tomorrow.", nameof(option))
        };
        reminder.Snooze(until, now);
        await reminders.SaveAsync(ct);
        return ToDto(reminder);
    }

    private static DateTimeOffset TomorrowSameLocalTime(Reminder reminder, DateTimeOffset now)
    {
        var tz = Reminder.ResolveTimeZone(reminder.TimeZoneId);
        var localNow = TimeZoneInfo.ConvertTime(now, tz);
        var dueLocal = TimeZoneInfo.ConvertTime(reminder.DueAtUtc, tz);
        var tomorrow = localNow.Date.AddDays(1).Add(dueLocal.TimeOfDay);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(tomorrow, DateTimeKind.Unspecified), tz), TimeSpan.Zero);
    }

    private async Task<long?> ValidateAssigneeAsync(Guid? assignedUserPublicId, CancellationToken ct)
    {
        if (assignedUserPublicId is null) return null;
        RoleGuard.Require(currentCompany.Role, _options.AssignAllowedRoles);
        var assignedUserId = members is null ? null
            : await members.ResolveActiveMemberIdAsync(currentCompany.CompanyId, assignedUserPublicId.Value, ct);
        return assignedUserId ?? throw new ReminderAssigneeNotMemberException();
    }

    private async Task NotifyAssigneeAsync(Reminder reminder, long assignee, CancellationToken ct)
    {
        var notification = UserNotification.Create(reminder.CompanyId, assignee, NotificationKind.ReminderAssigned,
            $"Te asignaron un recordatorio: {reminder.Title}", reminder.Detail, "/recordatorios",
            $"reminder-assigned:{reminder.PublicId}:{assignee}", DateTimeOffset.UtcNow);
        foreach (var channel in channels) await channel.SendAsync(notification, ct);
    }

    private async Task<Reminder> RequireVisibleAsync(Guid publicId, CancellationToken ct) =>
        await reminders.FindVisibleAsync(currentCompany.CompanyId, currentCompany.UserId, publicId, ct)
        ?? throw new ReminderNotFoundException();

    private static ReminderRecurrence ParseRecurrence(string value) =>
        Enum.TryParse<ReminderRecurrence>(value, ignoreCase: true, out var parsed)
            ? parsed
            : throw new ArgumentException($"Recurrencia no válida: '{value}'. Usa None, Daily, Weekly, Monthly o Yearly.");

    private ReminderDto ToDto(Reminder r) => new(r.PublicId, r.Title, r.Detail, r.DueAtUtc, r.TimeZoneId,
        r.Recurrence.ToString(), r.Status.ToString(), r.Urgent, r.Source.ToString(),
        r.OwnerUserId == currentCompany.UserId, r.AssignedUserId == currentCompany.UserId, r.AssignedUserId is not null, r.SeriesId, r.NotifiedAt, r.CompletedAt);
}

/// <summary>Notificaciones in-app y preferencias del usuario en la empresa activa.</summary>
public sealed class NotificationsService(
    IUserNotificationRepository notifications,
    INotificationPreferenceRepository preferences,
    ICurrentCompanyContext currentCompany,
    IOptions<NotificationOptions> options)
{
    public async Task<IReadOnlyList<NotificationDto>> ListAsync(int take, CancellationToken ct)
    {
        var items = await notifications.ListAsync(currentCompany.CompanyId, currentCompany.UserId, take, ct);
        return items.Select(n => new NotificationDto(n.PublicId, n.Kind.ToString(), n.Title, n.Body,
            n.Link, n.IsRead, n.CreatedAt)).ToList();
    }

    public Task<int> UnreadCountAsync(CancellationToken ct) =>
        notifications.UnreadCountAsync(currentCompany.CompanyId, currentCompany.UserId, ct);

    public async Task MarkReadAsync(Guid publicId, CancellationToken ct)
    {
        var notification = await notifications.FindAsync(currentCompany.CompanyId, currentCompany.UserId, publicId, ct)
            ?? throw new NotificationNotFoundException();
        notification.MarkRead(DateTimeOffset.UtcNow);
        await notifications.SaveAsync(ct);
    }

    public Task MarkAllReadAsync(CancellationToken ct) =>
        notifications.MarkAllReadAsync(currentCompany.CompanyId, currentCompany.UserId, DateTimeOffset.UtcNow, ct);

    public async Task<NotificationPreferenceDto> GetPreferencesAsync(CancellationToken ct)
    {
        var preference = await preferences.FindAsync(currentCompany.CompanyId, currentCompany.UserId, ct);
        return preference is null
            ? new NotificationPreferenceDto(options.Value.DefaultTimeZoneId, null, null, true, true)
            : ToDto(preference);
    }

    public async Task<NotificationPreferenceDto> UpdatePreferencesAsync(
        NotificationPreferenceDto input, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var preference = await preferences.FindAsync(currentCompany.CompanyId, currentCompany.UserId, ct);
        if (preference is null)
        {
            preference = NotificationPreference.Create(
                currentCompany.CompanyId, currentCompany.UserId, input.TimeZoneId, now);
            preference.Update(input.TimeZoneId, ParseTime(input.QuietFrom), ParseTime(input.QuietUntil),
                input.RemindersEnabled, input.SystemEnabled, now);
            await preferences.AddAsync(preference, ct);
        }
        else
        {
            preference.Update(input.TimeZoneId, ParseTime(input.QuietFrom), ParseTime(input.QuietUntil),
                input.RemindersEnabled, input.SystemEnabled, now);
            await preferences.SaveAsync(ct);
        }
        return ToDto(preference);
    }

    private static TimeOnly? ParseTime(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null
        : TimeOnly.TryParse(value, out var parsed) ? parsed
        : throw new ArgumentException($"Hora no válida: '{value}'. Usa formato HH:mm.");

    private static NotificationPreferenceDto ToDto(NotificationPreference p) => new(p.TimeZoneId,
        p.QuietFrom?.ToString("HH:mm"), p.QuietUntil?.ToString("HH:mm"), p.RemindersEnabled, p.SystemEnabled);
}
