using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Services;
using Api.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared;

namespace Api.Controllers;

[ApiController]
[Authorize]
[Tags("Accounts")]
[Route("api/companies/{companyPublicId:guid}/accounts")]
public sealed class AccountsController(
    ICurrentCompanyContext currentCompany, AccountsService accounts, ChartOfAccountsTemplateService chartTemplate) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<AccountDto>>> Get(
        [FromQuery] Guid? parent, [FromQuery] AccountNature? nature, [FromQuery] AccountType? type,
        [FromQuery] bool? isActive, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        var (validatedPage, validatedPageSize) = PaginationRequest.Validate(page, pageSize);

        var (items, totalItems) = await accounts.ListAsync(
            currentCompany.CompanyId, parent, nature, type, isActive, validatedPage, validatedPageSize, cancellationToken);

        return Ok(new PagedResult<AccountDto>(items, validatedPage, validatedPageSize, totalItems));
    }

    [HttpGet("{publicId:guid}")]
    public async Task<ActionResult<AccountDto>> GetByPublicId(Guid publicId, CancellationToken cancellationToken)
    {
        var dto = await accounts.GetByPublicIdAsync(currentCompany.CompanyId, publicId, cancellationToken);
        return dto is null ? NotFoundProblem() : Ok(dto);
    }

    /// <summary>Alta de una cuenta del catálogo de la empresa. Solo rol Admin.</summary>
    [HttpPost]
    public async Task<ActionResult<AccountDto>> Post(Guid companyPublicId, [FromBody] CreateAccountBody body, CancellationToken cancellationToken)
    {
        var dto = await accounts.CreateAsync(currentCompany.CompanyId, new CreateAccountRequest(
            body.Code, body.Name, body.Nature!.Value, body.Type!.Value, body.ParentPublicId,
            body.AllowsPosting, body.RequiresCostCenter, body.RequiresParty, ActorFromToken()), cancellationToken);

        return CreatedAtAction(nameof(GetByPublicId), new { companyPublicId, publicId = dto.PublicId }, dto);
    }

    public sealed record CreateAccountBody(
        [Required(ErrorMessage = "El código es obligatorio.")]
        [MaxLength(50, ErrorMessage = "El código admite como máximo 50 caracteres.")]
        string Code,
        [Required(ErrorMessage = "El nombre es obligatorio.")]
        [MaxLength(200, ErrorMessage = "El nombre admite como máximo 200 caracteres.")]
        string Name,
        [Required(ErrorMessage = "La naturaleza es obligatoria.")]
        [EnumDataType(typeof(AccountNature), ErrorMessage = "La naturaleza no es válida.")]
        [property: JsonConverter(typeof(JsonStringEnumConverter<AccountNature>))]
        AccountNature? Nature,
        [Required(ErrorMessage = "El tipo de cuenta es obligatorio.")]
        [EnumDataType(typeof(AccountType), ErrorMessage = "El tipo de cuenta no es válido.")]
        [property: JsonConverter(typeof(JsonStringEnumConverter<AccountType>))]
        AccountType? Type,
        Guid? ParentPublicId,
        bool AllowsPosting,
        bool RequiresCostCenter = false,
        bool RequiresParty = false);

    /// <summary>
    /// Aplica la plantilla básica de plan de cuentas del país de la empresa (MX o CO). Idempotente: no duplica
    /// ni pisa cuentas existentes. Solo rol Admin.
    /// </summary>
    [HttpPost("template")]
    public async Task<ActionResult<ChartOfAccountsTemplateResultDto>> PostTemplate(CancellationToken cancellationToken) =>
        Ok(await chartTemplate.ApplyForCurrentCompanyAsync(ActorFromToken(), cancellationToken));

    private string ActorFromToken() => User.FindFirstValue(JwtRegisteredClaimNames.Sub)!;

    private ObjectResult NotFoundProblem() => new(new ProblemDetails
    {
        Status = StatusCodes.Status404NotFound,
        Title = "Cuenta no encontrada"
    })
    {
        StatusCode = StatusCodes.Status404NotFound
    };
}
