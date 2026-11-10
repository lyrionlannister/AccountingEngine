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

    private ObjectResult NotFoundProblem() => new(new ProblemDetails
    {
        Status = StatusCodes.Status404NotFound,
        Title = "Centro de costo no encontrado"
    })
    {
        StatusCode = StatusCodes.Status404NotFound
    };
}
