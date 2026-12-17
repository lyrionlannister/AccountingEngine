using System.ComponentModel.DataAnnotations;
using Accounting.Services;
using Companies.DTOs;
using Companies.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Api.Controllers;

[ApiController]
[Route("api/users")]
public sealed class UsersController : ControllerBase
{
    private readonly RegisterTenantWithOwnerService _register;
    private readonly ChartOfAccountsTemplateService _chartTemplate;

    public UsersController(RegisterTenantWithOwnerService register, ChartOfAccountsTemplateService chartTemplate)
    {
        _register = register;
        _chartTemplate = chartTemplate;
    }

    public sealed record RegisterBody(
        [Required(ErrorMessage = "El correo es obligatorio.")]
        [EmailAddress(ErrorMessage = "El correo no tiene un formato válido.")]
        string Email,
        [Required(ErrorMessage = "La contraseña es obligatoria.")] string Password,
        [Required(ErrorMessage = "El nombre de la empresa matriz (tenant) es obligatorio.")] string TenantName,
        [Required(ErrorMessage = "El nombre de la empresa es obligatorio.")] string CompanyName,
        // Se normaliza en el servicio (trim + mayúsculas); solo se admiten MX y CO.
        [Required(ErrorMessage = "El código de país es obligatorio.")]
        string CountryCode);

    public sealed record RegisterResponse(Guid OwnerPublicId, Guid TenantPublicId, Guid CompanyPublicId, Guid MembershipPublicId);

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("register")]
    public async Task<ActionResult<RegisterResponse>> Register([FromBody] RegisterBody body, CancellationToken cancellationToken)
    {
        var result = await _register.RegisterAsync(
            new RegisterTenantWithOwnerRequest(body.Email, body.Password, body.TenantName, body.CompanyName, body.CountryCode),
            cancellationToken);

        // La empresa nace con la plantilla de cuentas de su país; si esto fallara, se puede reaplicar con
        // POST /api/companies/{id}/accounts/template (idempotente).
        await _chartTemplate.ApplyAsync(
            result.CompanyId, result.CountryCode, result.OwnerPublicId.ToString(), cancellationToken);

        return StatusCode(StatusCodes.Status201Created, new RegisterResponse(
            result.OwnerPublicId, result.TenantPublicId, result.CompanyPublicId, result.MembershipPublicId));
    }
}
