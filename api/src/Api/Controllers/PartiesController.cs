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
[Tags("Parties")]
[Route("api/companies/{companyPublicId:guid}/parties")]
public sealed class PartiesController(ICurrentCompanyContext currentCompany, PartiesService parties) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<PartyDto>>> Get(
        [FromQuery] bool? isActive, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        var (validatedPage, validatedPageSize) = PaginationRequest.Validate(page, pageSize);

        var (items, totalItems) = await parties.ListAsync(
            currentCompany.CompanyId, isActive, validatedPage, validatedPageSize, cancellationToken);

        return Ok(new PagedResult<PartyDto>(items, validatedPage, validatedPageSize, totalItems));
    }

    [HttpGet("{publicId:guid}")]
    public async Task<ActionResult<PartyDto>> GetByPublicId(Guid publicId, CancellationToken cancellationToken)
    {
        var dto = await parties.GetByPublicIdAsync(currentCompany.CompanyId, publicId, cancellationToken);
        return dto is null ? NotFoundProblem() : Ok(dto);
    }

    /// <summary>Alta de un tercero en la empresa. Solo rol Admin.</summary>
    [HttpPost]
    public async Task<ActionResult<PartyDto>> Post(Guid companyPublicId, [FromBody] CreateMasterDataBody body, CancellationToken cancellationToken)
    {
        var dto = await parties.CreateAsync(currentCompany.CompanyId, new CreateMasterDataRequest(body.Code, body.Name, ActorFromToken()), cancellationToken);
        return CreatedAtAction(nameof(GetByPublicId), new { companyPublicId, publicId = dto.PublicId }, dto);
    }

    /// <summary>Renombra el tercero (el código no cambia). Solo rol Admin.</summary>
    [HttpPut("{publicId:guid}")]
    public async Task<ActionResult<PartyDto>> Put(Guid publicId, [FromBody] UpdateMasterDataBody body, CancellationToken cancellationToken) =>
        Ok(await parties.UpdateAsync(currentCompany.CompanyId, publicId,
            new UpdateMasterDataRequest(body.Name, ActorFromToken()), cancellationToken));

    /// <summary>Desactiva el tercero si ningún borrador vivo lo usa. Solo rol Admin.</summary>
    [HttpPost("{publicId:guid}/deactivation")]
    public async Task<ActionResult<PartyDto>> Deactivate(Guid publicId, CancellationToken cancellationToken) =>
        Ok(await parties.DeactivateAsync(currentCompany.CompanyId, publicId, ActorFromToken(), cancellationToken));

    /// <summary>Reactiva el tercero. Solo rol Admin.</summary>
    [HttpPost("{publicId:guid}/activation")]
    public async Task<ActionResult<PartyDto>> Activate(Guid publicId, CancellationToken cancellationToken) =>
        Ok(await parties.ActivateAsync(currentCompany.CompanyId, publicId, ActorFromToken(), cancellationToken));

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
        Title = "Tercero no encontrado"
    })
    {
        StatusCode = StatusCodes.Status404NotFound
    };
}
