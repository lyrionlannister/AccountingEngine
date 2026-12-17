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
                "Sin permiso de administrador",
                (string?)"Solo un administrador de la empresa puede hacer esto."),
            MembershipTargetNotFoundException => (
                (int?)StatusCodes.Status404NotFound,
                "No encontrado",
                (string?)"La cuenta o membresía no existe o no está verificada."),
            MembershipRuleException rule => (
                (int?)StatusCodes.Status409Conflict,
                "Operación no permitida",
                (string?)rule.Message),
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
