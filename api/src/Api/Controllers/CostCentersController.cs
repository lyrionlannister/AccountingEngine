using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Accounting.DTOs;
using Accounting.Services;
using Api.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared;

namespace Api.Controllers;

[ApiController]
[Authorize]
[Tags("Cost Centers")]
[Route("api/companies/{companyPublicId:guid}/cost-centers")]
public sealed class CostCentersController(ICurrentCompanyContext currentCompany, CostCentersService costCenters) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<CostCenterDto>>> Get(
        [FromQuery] bool? isActive, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        var (validatedPage, validatedPageSize) = PaginationRequest.Validate(page, pageSize);

        var (items, totalItems) = await costCenters.ListAsync(
            currentCompany.CompanyId, isActive, validatedPage, validatedPageSize, cancellationToken);

        return Ok(new PagedResult<CostCenterDto>(items, validatedPage, validatedPageSize, totalItems));
    }

    [HttpGet("{publicId:guid}")]
    public async Task<ActionResult<CostCenterDto>> GetByPublicId(Guid publicId, CancellationToken cancellationToken)
    {
        var dto = await costCenters.GetByPublicIdAsync(currentCompany.CompanyId, publicId, cancellationToken);
        return dto is null ? NotFoundProblem() : Ok(dto);
    }

    /// <summary>Alta de un centro de costo en la empresa. Solo rol Admin.</summary>
    [HttpPost]
    public async Task<ActionResult<CostCenterDto>> Post(Guid companyPublicId, [FromBody] CreateMasterDataBody body, CancellationToken cancellationToken)
    {
        var dto = await costCenters.CreateAsync(currentCompany.CompanyId, new CreateMasterDataRequest(body.Code, body.Name, ActorFromToken()), cancellationToken);
        return CreatedAtAction(nameof(GetByPublicId), new { companyPublicId, publicId = dto.PublicId }, dto);
    }

    public sealed record CreateMasterDataBody(
        [Required(ErrorMessage = "El código es obligatorio.")]
        [MaxLength(50, ErrorMessage = "El código admite como máximo 50 caracteres.")]
        string Code,
        [Required(ErrorMessage = "El nombre es obligatorio.")]
        [MaxLength(200, ErrorMessage = "El nombre admite como máximo 200 caracteres.")]
        string Name);

    private string ActorFromToken() => User.FindFirstValue(JwtRegisteredClaimNames.Sub)!;

    private ObjectResult NotFoundProblem() => new(new ProblemDetails
    {
        Status = StatusCodes.Status404NotFound,
        Title = "Centro de costo no encontrado"
    })
    {
        StatusCode = StatusCodes.Status404NotFound
    };
}
