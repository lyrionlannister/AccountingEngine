using Microsoft.AspNetCore.Mvc;

namespace Api.Middleware;

/// <summary>
/// Defensa anti-CSRF complementaria a SameSite=Lax de la cookie de sesión: una petición que cambia estado
/// y trae un Origin ajeno se rechaza. Sin Origin pasa (escritorio, herramientas): esos clientes no mandan
/// la cookie del navegador. Los GET nunca se bloquean porque no cambian estado.
/// </summary>
public sealed class OriginCheckMiddleware
{
    private readonly RequestDelegate _next;
    private readonly HashSet<string> _allowedOrigins;

    public OriginCheckMiddleware(RequestDelegate next, IConfiguration configuration)
    {
        _next = next;
        _allowedOrigins = (configuration["Cors:AllowedOrigins"] ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(origin => origin.TrimEnd('/'))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var method = context.Request.Method;
        var changesState = HttpMethods.IsPost(method) || HttpMethods.IsPut(method)
            || HttpMethods.IsPatch(method) || HttpMethods.IsDelete(method);
        var origin = context.Request.Headers.Origin.ToString();

        if (changesState && origin.Length > 0 && !_allowedOrigins.Contains(origin))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(
                new ProblemDetails
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "Origen no permitido",
                    Detail = "La solicitud proviene de un sitio no autorizado."
                },
                options: null,
                contentType: "application/problem+json",
                cancellationToken: context.RequestAborted);
            return;
        }

        await _next(context);
    }
}
