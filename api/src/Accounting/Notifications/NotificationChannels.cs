using Accounting.Domain.Notifications;
using Microsoft.Extensions.Logging;
using Shared;

namespace Accounting.Notifications;

/// <summary>
/// Canal de entrega de notificaciones. El único es el aviso dentro de la aplicación;
/// otro canal se agrega como una implementación más de esta interfaz.
/// </summary>
public interface INotificationChannel
{
    string Key { get; }
    /// <returns>true si la notificación quedó entregada/creada; false si ya existía (deduplicación).</returns>
    Task<bool> SendAsync(UserNotification notification, CancellationToken ct);
}

/// <summary>
/// Aviso en vivo de que nació una notificación, para que la campana se refresque sin esperar el sondeo.
/// Lo implementa la capa de API sobre el hub de sesiones existente (grupo por usuario); Accounting no
/// conoce SignalR. El aviso lleva solo el id: el cliente vuelve a leer la lista por el API, así ninguna
/// notificación de otra empresa se pinta en la activa. Si el empuje falla, la notificación ya quedó
/// guardada y el sondeo de la campana la recoge igual.
/// </summary>
public interface INotificationPushNotifier
{
    Task NotifyCreatedAsync(UserNotification notification, CancellationToken ct);
}

public sealed class InAppNotificationChannel(
    IUserNotificationRepository notifications, INotificationPushNotifier? push = null) : INotificationChannel
{
    public string Key => "in-app";

    public async Task<bool> SendAsync(UserNotification notification, CancellationToken ct)
    {
        var created = await notifications.AddIfNewAsync(notification, ct);
        if (created && push is not null)
        {
            try
            {
                await push.NotifyCreatedAsync(notification, ct);
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                // El empuje es un atajo, no la entrega: la notificación ya está guardada y la campana
                // la recoge en su sondeo. Un hub caído no debe tumbar el despacho ni el aviso al asignado.
            }
        }
        return created;
    }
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
