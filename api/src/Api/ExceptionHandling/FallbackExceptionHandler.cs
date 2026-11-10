using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Api.ExceptionHandling;

/// <summary>
/// Red de seguridad final: cualquier excepción que ningún otro <see cref="IExceptionHandler"/> haya
/// mapeado llega aquí. Debe ser el último registrado en Program.cs -- si se registra antes que los
/// demás, los intercepta a todos con este 500 genérico (ver AuthExceptionHandler, que tenía justo ese bug).
/// </summary>
public sealed class FallbackExceptionHandler(ILogger<FallbackExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        logger.LogError(exception, "Excepción no mapeada en {Path}", httpContext.Request.Path);

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await httpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = StatusCodes.Status500InternalServerError,
            Title = "Error interno",
            Detail = "Ocurrió un error inesperado. Intenta de nuevo más tarde."
        }, cancellationToken);

        return true;
    }
}
