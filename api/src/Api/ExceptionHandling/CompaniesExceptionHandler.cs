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
            UnsupportedCountryException => (
                StatusCodes.Status422UnprocessableEntity,
                "País no soportado",
                (string?)"Solo se admiten empresas de México (MX) y Colombia (CO); cada una contabiliza en su moneda base (MXN o COP)."),
            NotCompanyAdminException => (
                StatusCodes.Status403Forbidden,
                "Se requiere rol Admin",
                "Tu rol en esta empresa no es Admin."),
            CompanyMembershipNotFoundException => (
                StatusCodes.Status404NotFound,
                "Empresa no encontrada",
                "No tienes una membresía activa en esta empresa."),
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
