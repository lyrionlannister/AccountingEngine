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
    AccountBalanceSnapshotsQueryService snapshotsQuery,
    AccountingExportsService exports) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<TrialBalanceResult>> Get(
        [FromQuery] Guid period, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        var companyId = currentCompany.CompanyId;

        var accountingPeriod = await accountingPeriods.FindByPublicIdAsync(companyId, period, cancellationToken);
        if (accountingPeriod is null)
            return NotFoundProblem();

        var (validatedPage, validatedPageSize) = PaginationRequest.Validate(page, pageSize);

        var (items, totalItems, totals) = await snapshotsQuery.GetTrialBalanceAsync(
            companyId, accountingPeriod.Id, validatedPage, validatedPageSize, cancellationToken);

        return Ok(new TrialBalanceResult(items, validatedPage, validatedPageSize, totalItems, totals));
    }

    /// <summary>Balance completo del período como Excel (.xlsx) o PDF, generado en el servidor.</summary>
    [HttpGet("export")]
    public async Task<IActionResult> Export(
        [FromQuery] Guid period, [FromQuery] string? format, CancellationToken cancellationToken)
    {
        var export = await exports.ExportTrialBalanceAsync(
            currentCompany.CompanyId, period, ExportDownload.ParseFormat(format), cancellationToken);
        return export is null ? NotFoundProblem() : ExportDownload.File(this, export);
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
