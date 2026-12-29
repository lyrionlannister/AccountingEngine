using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Accounting.Services;
using Api.Contracts;
using Companies.DTOs;
using Companies.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared;

namespace Api.Controllers;

[ApiController]
[Authorize]
[Tags("Companies")]
[Route("api/companies")]
public sealed class CompaniesController(
    CompaniesQueryService companies,
    CreateAdditionalCompanyService createAdditionalCompany,
    ChartOfAccountsTemplateService chartTemplate,
    CurrentCompanyContext currentCompany,
    UpdateCompanyNameService updateCompanyName) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<CompanyMembershipDto>>> GetMine(
        [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        var (validatedPage, validatedPageSize) = PaginationRequest.Validate(page, pageSize);

        var all = await companies.GetMyMembershipsAsync(UserIdFromToken(), cancellationToken);
        var items = all.Skip((validatedPage - 1) * validatedPageSize).Take(validatedPageSize).ToList();

        return Ok(new PagedResult<CompanyMembershipDto>(items, validatedPage, validatedPageSize, all.Count));
    }

    public sealed record CreateCompanyBody(
        [Required(ErrorMessage = "El nombre de la empresa es obligatorio.")]
        [MaxLength(200, ErrorMessage = "El nombre admite como máximo 200 caracteres.")]
        string Name,
        // Se normaliza en el servicio (trim + mayúsculas); solo MX (MXN) y CO (COP).
        [Required(ErrorMessage = "El código de país es obligatorio.")]
        string CountryCode,
        Guid? BasedOnCompanyPublicId = null);

    /// <summary>
    /// Crea una empresa adicional en el tenant del usuario (debe ser Admin de alguna empresa de ese tenant) y lo
    /// deja Admin de la nueva. Con <c>basedOnCompanyPublicId</c> se elige el tenant si es Admin en varios.
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<CompanyDto>> Post([FromBody] CreateCompanyBody body, CancellationToken cancellationToken)
    {
        var result = await createAdditionalCompany.CreateAsync(new CreateAdditionalCompanyRequest(
            UserIdFromToken(), body.Name, body.CountryCode, body.BasedOnCompanyPublicId), cancellationToken);

        // La empresa nace con la plantilla de cuentas de su país; reaplicable e idempotente por
        // POST /api/companies/{id}/accounts/template si esto fallara.
        currentCompany.BeginProvisioning(result.CompanyId, result.CountryCode);
        await chartTemplate.ApplyAsync(
            result.CompanyId, result.CountryCode, UserIdFromToken().ToString(), cancellationToken);

        return StatusCode(StatusCodes.Status201Created, new CompanyDto(
            result.CompanyPublicId, result.Name, result.CountryCode, result.BaseCurrencyCode, IsActive: true));
    }

    [HttpGet("{companyPublicId:guid}")]
    public async Task<ActionResult<CompanyDto>> GetByPublicId(Guid companyPublicId, CancellationToken cancellationToken)
    {
        var dto = await companies.GetByPublicIdForUserAsync(UserIdFromToken(), companyPublicId, cancellationToken);
        return dto is null ? NotFoundProblem() : Ok(dto);
    }

    public sealed record UpdateCompanyBody(
        [Required(ErrorMessage = "El nombre de la empresa es obligatorio.")]
        [MaxLength(200, ErrorMessage = "El nombre admite como máximo 200 caracteres.")]
        string Name);

    /// <summary>
    /// Renombra la empresa. Solo rol Admin de esa empresa. País y moneda base no se editan; los datos
    /// fiscales viven en la configuración de facturación.
    /// </summary>
    [HttpPut("{companyPublicId:guid}")]
    public async Task<ActionResult<CompanyDto>> Put(
        Guid companyPublicId, [FromBody] UpdateCompanyBody body, CancellationToken cancellationToken)
    {
        var dto = await updateCompanyName.RenameAsync(companyPublicId, body.Name, cancellationToken);
        return dto is null ? NotFoundProblem() : Ok(dto);
    }

    private long UserIdFromToken() => long.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    private ObjectResult NotFoundProblem() => new(new ProblemDetails
    {
        Status = StatusCodes.Status404NotFound,
        Title = "Empresa no encontrada"
    })
    {
        StatusCode = StatusCodes.Status404NotFound
    };
}
