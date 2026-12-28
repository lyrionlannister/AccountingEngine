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
            MembershipAlreadyExistsException => (
                StatusCodes.Status409Conflict,
                "Ya es miembro de la empresa",
                "Ese usuario ya tiene una membresía activa en esta empresa."),
            MembershipTargetUserNotFoundException => (
                StatusCodes.Status404NotFound,
                "Usuario no encontrado",
                "No hay un usuario registrado y verificado con ese correo o identificador."),
            NoAdminTenantException => (
                StatusCodes.Status403Forbidden,
                "Se requiere ser Admin de una empresa",
                "Para crear otra empresa debes ser Admin de alguna empresa existente."),
            AmbiguousTenantException => (
                StatusCodes.Status422UnprocessableEntity,
                "Varios tenants posibles",
                "Eres Admin en varios tenants; indica la empresa de referencia para elegir en cuál crear la nueva."),
            CompanyMembershipNotFoundException => (
                StatusCodes.Status404NotFound,
                "Empresa no encontrada",
                "No tienes una membresía activa en esta empresa."),
            CompanyMemberNotFoundException => (
                StatusCodes.Status404NotFound,
                "Miembro no encontrado",
                "Esa membresía no existe o ya fue revocada."),
            LastCompanyAdminException => (
                StatusCodes.Status409Conflict,
                "Operación no permitida",
                "La empresa no puede quedarse sin administrador."),
            MembershipRuleException rule => (
                StatusCodes.Status409Conflict,
                "Operación no permitida",
                rule.Message),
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
