using Accounting.Domain.Notifications;
using Microsoft.Extensions.Logging;
using Shared;

namespace Accounting.Notifications;

/// <summary>
/// Canal de entrega de notificaciones. Fase 1: solo in-app. Correo y WhatsApp serán
/// adaptadores nuevos tras esta interfaz, sin tocar el dominio ni el worker.
/// </summary>
public interface INotificationChannel
{
    string Key { get; }
    /// <returns>true si la notificación quedó entregada/creada; false si ya existía (deduplicación).</returns>
    Task<bool> SendAsync(UserNotification notification, CancellationToken ct);
}

public sealed class InAppNotificationChannel(IUserNotificationRepository notifications) : INotificationChannel
{
    public string Key => "in-app";
    public Task<bool> SendAsync(UserNotification notification, CancellationToken ct) =>
        notifications.AddIfNewAsync(notification, ct);
}

/// <summary>Eventos del sistema que avisan a los Admin de la empresa, una sola vez por evento.</summary>
public interface ISystemNotifier
{
    Task NotifyAdminsAsync(long companyId, NotificationKind kind, string title, string? body,
        string? link, string dedupeKey, CancellationToken ct);
}

public sealed class SystemNotifier(
    IEnumerable<INotificationChannel> channels,
    ICompanyMemberDirectory members,
    INotificationPreferenceRepository preferences,
    ILogger<SystemNotifier> logger) : ISystemNotifier
{
    public async Task NotifyAdminsAsync(long companyId, NotificationKind kind, string title, string? body,
        string? link, string dedupeKey, CancellationToken ct)
    {
        var adminIds = await members.ListUserIdsByRoleAsync(companyId, "Admin", ct);
        var now = DateTimeOffset.UtcNow;
        foreach (var userId in adminIds)
        {
            var preference = await preferences.FindAsync(companyId, userId, ct);
            if (preference is not null && !preference.IsEnabled(kind)) continue;
            var notification = UserNotification.Create(companyId, userId, kind, title, body, link, dedupeKey, now);
            foreach (var channel in channels)
            {
                var created = await channel.SendAsync(notification, ct);
                logger.LogInformation("Notificación {Kind} empresa {CompanyId} canal {Channel} creada {Created}",
                    kind, companyId, channel.Key, created);
            }
        }
    }
}
