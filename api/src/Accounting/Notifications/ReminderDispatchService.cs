using Accounting.Domain.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Accounting.Notifications;

/// <summary>
/// Despacho de recordatorios vencidos (lo invoca el worker). Idempotente por recordatorio+ocurrencia:
/// la clave de deduplicación lleva el vencimiento, así un reintento no avisa dos veces. Respeta horas
/// silenciosas posponiendo el aviso salvo urgentes; al avisar una recurrente crea la siguiente.
/// </summary>
public sealed class ReminderDispatchService(
    IDueReminderClaimer claimer,
    IReminderRepository reminders,
    IEnumerable<INotificationChannel> channels,
    INotificationPreferenceRepository preferences,
    IOptions<NotificationOptions> options,
    ILogger<ReminderDispatchService> logger)
{
    public async Task<int> DispatchDueAsync(DateTimeOffset now, CancellationToken ct)
    {
        var due = await claimer.ClaimDueAsync(now, options.Value.WorkerBatchSize, ct);
        var notified = 0;
        foreach (var reminder in due)
        {
            var preference = await preferences.FindAsync(reminder.CompanyId, reminder.RecipientUserId, ct);
            if (!reminder.Urgent && preference?.QuietUntilUtc(now) is { } quietUntil && quietUntil > now)
            {
                reminder.Snooze(quietUntil, now);
                continue;
            }
            if (preference is null || preference.IsEnabled(NotificationKind.Reminder))
            {
                var notification = UserNotification.Create(reminder.CompanyId, reminder.RecipientUserId,
                    NotificationKind.Reminder, reminder.Title, reminder.Detail, "/recordatorios",
                    $"reminder:{reminder.Id}:{reminder.DueAtUtc.UtcTicks}", now);
                foreach (var channel in channels) await channel.SendAsync(notification, ct);
                notified++;
            }
            reminder.MarkNotified(now);
            if (reminder.NextOccurrence(now) is { } next
                && !await reminders.OccurrenceExistsAsync(next.CompanyId, next.SeriesId, next.DueAtUtc, ct))
                await reminders.AddAsync(next, ct);
        }
        await claimer.SaveAsync(ct);
        if (due.Count > 0)
            logger.LogInformation("Recordatorios vencidos {Due}, avisados {Notified}", due.Count, notified);
        return notified;
    }
}
