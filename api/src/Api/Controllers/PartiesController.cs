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

    private ObjectResult NotFoundProblem() => new(new ProblemDetails
    {
        Status = StatusCodes.Status404NotFound,
        Title = "Tercero no encontrado"
    })
    {
        StatusCode = StatusCodes.Status404NotFound
    };
}
