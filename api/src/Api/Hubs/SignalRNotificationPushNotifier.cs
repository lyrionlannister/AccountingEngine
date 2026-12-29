using Accounting.Domain.Notifications;
using Accounting.Notifications;
using Microsoft.AspNetCore.SignalR;

namespace Api.Hubs;

/// <summary>
/// Empuja el aviso de notificación nueva por el mismo hub y grupo por usuario que ya usa el aviso de
/// sesión vencida: no abre otra conexión ni toca la sesión. Solo viaja el id público; el contenido se
/// lee por el API con la empresa activa, así no se filtra nada de otra empresa.
/// </summary>
public sealed class SignalRNotificationPushNotifier(IHubContext<SessionHub> hub) : INotificationPushNotifier
{
    public Task NotifyCreatedAsync(UserNotification notification, CancellationToken ct) =>
        hub.Clients.Group(SessionHub.GroupName(notification.UserId.ToString()))
            .SendAsync(SessionHub.NotificationCreatedEvent, new { publicId = notification.PublicId }, ct);
}
