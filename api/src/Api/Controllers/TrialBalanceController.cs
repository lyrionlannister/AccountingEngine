using Accounting.Models;
using Accounting.Services;
using Api.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared;

namespace Api.Controllers;

[ApiController]
[Authorize]
[Tags("Trial Balance")]
[Route("api/companies/{companyPublicId:guid}/trial-balance")]
public sealed class TrialBalanceController(
    ICurrentCompanyContext currentCompany,
    IAccountingPeriodRepository accountingPeriods,
    AccountBalanceSnapshotsQueryService snapshotsQuery) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<TrialBalanceLine>>> Get(
        [FromQuery] Guid period, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        var companyId = currentCompany.CompanyId;

        var accountingPeriod = await accountingPeriods.FindByPublicIdAsync(companyId, period, cancellationToken);
        if (accountingPeriod is null)
            return NotFoundProblem();

        var (validatedPage, validatedPageSize) = PaginationRequest.Validate(page, pageSize);

        var (items, totalItems) = await snapshotsQuery.GetTrialBalanceAsync(
            companyId, accountingPeriod.Id, validatedPage, validatedPageSize, cancellationToken);

        return Ok(new PagedResult<TrialBalanceLine>(items, validatedPage, validatedPageSize, totalItems));
    }

    private ObjectResult NotFoundProblem() => new(new ProblemDetails
    {
        Status = StatusCodes.Status404NotFound,
        Title = "Período contable no encontrado"
    })
    {
        StatusCode = StatusCodes.Status404NotFound
    };
}
