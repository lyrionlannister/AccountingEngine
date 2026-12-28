using Auth.Services;
using Users.Services;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Api.ExceptionHandling;

public sealed class AuthExceptionHandler(ILogger<AuthExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, title, detail) = exception switch
        {
            InvalidCredentialsException => (StatusCodes.Status401Unauthorized, "Credenciales inválidas", (string?)null),
            SessionConflictException => (
                StatusCodes.Status409Conflict,
                "Ya existe una sesión activa",
                "Ya existe una sesión activa. Cierra sesión en tu otro dispositivo para iniciar aquí."),
            EmailNotVerifiedException => (
                StatusCodes.Status403Forbidden,
                "Correo sin verificar",
                (string?)"Verifica tu correo con el enlace que te enviamos antes de iniciar sesión."),
            InvalidMfaCodeException => (
                StatusCodes.Status401Unauthorized,
                "Código no válido",
                (string?)"El código de verificación no es válido."),
            SystemAuditAccessDeniedException => (
                StatusCodes.Status403Forbidden,
                "Sin acceso a esta auditoría",
                "No tienes permiso para consultar esta auditoría del sistema."),
            _ => ((int?)null, (string?)null, (string?)null)
        };

        if (status is null)
            return false;

        switch (exception)
        {
            case InvalidCredentialsException:
                logger.LogWarning(
                    "Intento de login fallido desde {RemoteIp}", httpContext.Connection.RemoteIpAddress);
                break;
            case SessionConflictException conflict:
                logger.LogWarning(
                    "Login rechazado por conflicto de sesión: usuario {UserId} ya tiene sesión activa, IP rechazada {RejectedIp}",
                    conflict.UserId, conflict.RejectedIp);
                break;
        }

        httpContext.Response.StatusCode = status.Value;
        await httpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail
        }, cancellationToken);

        return true;
    }
}
