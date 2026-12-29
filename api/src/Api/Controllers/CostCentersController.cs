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

    /// <summary>Renombra el centro de costo (el código no cambia). Solo rol Admin.</summary>
    [HttpPut("{publicId:guid}")]
    public async Task<ActionResult<CostCenterDto>> Put(Guid publicId, [FromBody] UpdateMasterDataBody body, CancellationToken cancellationToken) =>
        Ok(await costCenters.UpdateAsync(currentCompany.CompanyId, publicId,
            new UpdateMasterDataRequest(body.Name, ActorFromToken()), cancellationToken));

    /// <summary>Desactiva el centro de costo si ningún borrador vivo lo usa. Solo rol Admin.</summary>
    [HttpPost("{publicId:guid}/deactivation")]
    public async Task<ActionResult<CostCenterDto>> Deactivate(Guid publicId, CancellationToken cancellationToken) =>
        Ok(await costCenters.DeactivateAsync(currentCompany.CompanyId, publicId, ActorFromToken(), cancellationToken));

    /// <summary>Reactiva el centro de costo. Solo rol Admin.</summary>
    [HttpPost("{publicId:guid}/activation")]
    public async Task<ActionResult<CostCenterDto>> Activate(Guid publicId, CancellationToken cancellationToken) =>
        Ok(await costCenters.ActivateAsync(currentCompany.CompanyId, publicId, ActorFromToken(), cancellationToken));

    public sealed record UpdateMasterDataBody(
        [Required(ErrorMessage = "El nombre es obligatorio.")]
        [MaxLength(200, ErrorMessage = "El nombre admite como máximo 200 caracteres.")]
        string Name);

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
