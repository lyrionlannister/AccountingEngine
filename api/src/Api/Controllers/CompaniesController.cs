using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Accounting.Services;
using Api.Contracts;
using Companies.Domain.Enums;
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
    InviteMembershipService inviteMembership,
    ListCompanyMembersService listMembers,
    ChartOfAccountsTemplateService chartTemplate,
    CurrentCompanyContext currentCompany) : ControllerBase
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

    public sealed record InviteMembershipBody(
        string? Email,
        Guid? UserPublicId,
        [Required(ErrorMessage = "El rol es obligatorio.")]
        [EnumDataType(typeof(CompanyMembershipRole), ErrorMessage = "El rol no es válido.")]
        [property: JsonConverter(typeof(JsonStringEnumConverter<CompanyMembershipRole>))]
        CompanyMembershipRole? Role);

    /// <summary>Miembros activos de la empresa. Solo rol Admin.</summary>
    [HttpGet("{companyPublicId:guid}/memberships")]
    public async Task<ActionResult<IReadOnlyList<CompanyMemberDto>>> GetMemberships(CancellationToken cancellationToken) =>
        Ok(await listMembers.ListAsync(UserIdFromToken(), currentCompany.CompanyId, cancellationToken));

    /// <summary>
    /// Invita a la empresa a un usuario ya registrado, por correo o por su PublicId, con el rol indicado.
    /// Solo rol Admin. Si ya era miembro activo responde 409; si su membresía estaba revocada, la reactiva.
    /// </summary>
    [HttpPost("{companyPublicId:guid}/memberships")]
    public async Task<ActionResult<CompanyMemberDto>> PostMembership(
        [FromBody] InviteMembershipBody body, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(body.Email) && body.UserPublicId is null)
        {
            ModelState.AddModelError(nameof(body.Email), "Indica el correo o el identificador del usuario a invitar.");
            return ValidationProblem(ModelState);
        }

        var member = await inviteMembership.InviteAsync(new InviteMembershipRequest(
            UserIdFromToken(), currentCompany.CompanyId, body.Email, body.UserPublicId, body.Role!.Value),
            cancellationToken);

        return StatusCode(StatusCodes.Status201Created, member);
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
