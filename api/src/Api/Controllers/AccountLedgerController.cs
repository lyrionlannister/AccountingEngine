using Accounting.DTOs;
using Accounting.Services;
using Api.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared;

namespace Api.Controllers;

/// <summary>
/// Libro mayor de una cuenta del plan de cuentas: movimientos contabilizados en un rango de fechas, con saldo
/// inicial, saldo acumulado por movimiento y totales del rango. Lectura para cualquier rol de la empresa.
/// </summary>
[ApiController]
[Authorize]
[Tags("Account Ledger")]
[Route("api/companies/{companyPublicId:guid}/accounts/{accountPublicId:guid}/ledger")]
public sealed class AccountLedgerController(
    ICurrentCompanyContext currentCompany, AccountLedgerQueryService ledger, AccountingExportsService exports) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<AccountLedgerDto>> Get(
        Guid accountPublicId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        var (validatedPage, validatedPageSize) = PaginationRequest.Validate(page, pageSize);

        var result = await ledger.GetAsync(
            currentCompany.CompanyId, accountPublicId, from, to, validatedPage, validatedPageSize, cancellationToken);

        return result is null ? NotFoundProblem() : Ok(result);
    }

    /// <summary>Libro mayor completo del rango como Excel (.xlsx) o PDF, generado en el servidor.</summary>
    [HttpGet("export")]
    public async Task<IActionResult> Export(
        Guid accountPublicId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] string? format, CancellationToken cancellationToken)
    {
        var export = await exports.ExportAccountLedgerAsync(
            currentCompany.CompanyId, accountPublicId, from, to, ExportDownload.ParseFormat(format), cancellationToken);
        return export is null ? NotFoundProblem() : ExportDownload.File(this, export);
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
