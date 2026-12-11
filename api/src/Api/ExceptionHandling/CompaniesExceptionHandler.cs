using Companies.Services;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Api.ExceptionHandling;

public sealed class CompaniesExceptionHandler(ILogger<CompaniesExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, title, detail) = exception switch
        {
            NotCompanyAdminException => (
                (int?)StatusCodes.Status403Forbidden,
                "Rol insuficiente",
                (string?)"Solo un administrador de la empresa puede gestionar sus miembros."),
            MemberUserNotFoundException => (
                (int?)StatusCodes.Status404NotFound,
                "Usuario no encontrado",
                (string?)"No encontramos un usuario con ese correo."),
            MembershipAlreadyExistsException => (
                (int?)StatusCodes.Status409Conflict,
                "Ya es miembro",
                (string?)"Ese usuario ya es miembro de la empresa."),
            _ => ((int?)null, (string?)null, (string?)null)
        };

        if (status is null)
            return false;

        logger.LogWarning(exception, "Excepción de Companies mapeada en {Path}", httpContext.Request.Path);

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
