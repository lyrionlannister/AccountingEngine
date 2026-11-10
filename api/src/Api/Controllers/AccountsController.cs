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
public sealed class AccountsController(ICurrentCompanyContext currentCompany, AccountsService accounts) : ControllerBase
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

    private ObjectResult NotFoundProblem() => new(new ProblemDetails
    {
        Status = StatusCodes.Status404NotFound,
        Title = "Cuenta no encontrada"
    })
    {
        StatusCode = StatusCodes.Status404NotFound
    };
}
