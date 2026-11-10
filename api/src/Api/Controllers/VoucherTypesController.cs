using Accounting.DTOs;
using Accounting.Services;
using Api.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared;

namespace Api.Controllers;

[ApiController]
[Authorize]
[Tags("Voucher Types")]
[Route("api/companies/{companyPublicId:guid}/voucher-types")]
public sealed class VoucherTypesController(ICurrentCompanyContext currentCompany, VoucherTypesService voucherTypes) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<VoucherTypeDto>>> Get(
        [FromQuery] bool? isActive, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        var (validatedPage, validatedPageSize) = PaginationRequest.Validate(page, pageSize);

        var (items, totalItems) = await voucherTypes.ListAsync(
            currentCompany.CompanyId, isActive, validatedPage, validatedPageSize, cancellationToken);

        return Ok(new PagedResult<VoucherTypeDto>(items, validatedPage, validatedPageSize, totalItems));
    }

    [HttpGet("{publicId:guid}")]
    public async Task<ActionResult<VoucherTypeDto>> GetByPublicId(Guid publicId, CancellationToken cancellationToken)
    {
        var dto = await voucherTypes.GetByPublicIdAsync(currentCompany.CompanyId, publicId, cancellationToken);
        return dto is null ? NotFoundProblem() : Ok(dto);
    }

    private ObjectResult NotFoundProblem() => new(new ProblemDetails
    {
        Status = StatusCodes.Status404NotFound,
        Title = "Tipo de comprobante no encontrado"
    })
    {
        StatusCode = StatusCodes.Status404NotFound
    };
}
