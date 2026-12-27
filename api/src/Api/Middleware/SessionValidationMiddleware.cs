using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Api.Security;
using Auth.Services;
using Microsoft.AspNetCore.Authorization;
using Users.Services;

namespace Api.Middleware;

public sealed class SessionValidationMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IConfiguration _configuration;

    public SessionValidationMiddleware(RequestDelegate next, IConfiguration configuration)
    {
        _next = next;
        _configuration = configuration;
    }

    public async Task InvokeAsync(HttpContext context, ISessionStore sessions, IUserRepository users)
    {
        // La cookie viaja también al login y al registro: si su sesión ya fue revocada, rechazarla aquí impediría volver
        // a entrar hasta que venciera el JWT. Un endpoint anónimo atiende la petición como anónima.
        if (context.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            context.User = new ClaimsPrincipal(new ClaimsIdentity());

        if (context.User.Identity?.IsAuthenticated == true)
        {
            // Un ticket de hub no sirve para la API general.
            if (context.User.FindFirst(SessionClaims.Scope)?.Value == SessionClaims.HubScope
                && !context.Request.Path.StartsWithSegments("/hubs"))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            var sub = context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
            var sid = context.User.FindFirst(SessionClaims.SessionId)?.Value;

            if (!long.TryParse(sub, out var userId) || !Guid.TryParse(sid, out var sessionId))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            var session = await sessions.FindAsync(userId, sessionId, context.RequestAborted);
            if (session is null)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            if (SecurityOptions.BindSessionToIp(_configuration))
            {
                var remoteIp = context.Connection.RemoteIpAddress;
                var ip = remoteIp is null
                    ? string.Empty
                    : (remoteIp.IsIPv4MappedToIPv6 ? remoteIp.MapToIPv4() : remoteIp).ToString();
                if (!string.Equals(session.Ip, ip, StringComparison.OrdinalIgnoreCase))
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return;
                }
            }

            var user = await users.FindByIdAsync(userId, context.RequestAborted);
            if (user is null || !user.IsActive)
            {
                await sessions.RevokeAsync(userId, sessionId, context.RequestAborted);
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            await sessions.TouchAsync(userId, sessionId, context.RequestAborted);
        }

        await _next(context);
    }
}
