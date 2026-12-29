using System.IdentityModel.Tokens.Jwt;
using Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Api.Hubs;

[Authorize]
public sealed class SessionHub : Hub
{
    public const string SessionExpiredEvent = "session_expired";

    /// <summary>Notificación in-app nueva para el usuario del grupo: la campana vuelve a leer su lista.</summary>
    public const string NotificationCreatedEvent = "notification_created";

    public override async Task OnConnectedAsync()
    {
        if (Context.User?.FindFirst(SessionClaims.Scope)?.Value != SessionClaims.HubScope)
        {
            Context.Abort();
            return;
        }

        var userId = Context.User?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        if (userId is not null)
            await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(userId));

        await base.OnConnectedAsync();
    }

    public static string GroupName(string userId) => $"user:{userId}";
}
