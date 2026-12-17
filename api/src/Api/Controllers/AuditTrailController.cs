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
[Tags("Audit Trail")]
[Route("api/companies/{companyPublicId:guid}/audit-trail")]
public sealed class AuditTrailController(
    ICurrentCompanyContext currentCompany,
    AuditTrailQueryService auditTrailQuery) : ControllerBase
{
    /// <summary>Eventos de auditoría contable de la empresa, del más reciente al más antiguo.</summary>
    /// <param name="entry">PublicId de un asiento: solo sus eventos.</param>
    /// <param name="operation">Tipo de operación auditada.</param>
    /// <param name="from">Fecha inicial inclusiva (UTC).</param>
    /// <param name="to">Fecha final inclusiva (UTC).</param>
    [HttpGet]
    public async Task<ActionResult<PagedResult<AuditTrailEntryDto>>> Get(
        [FromQuery] Guid? entry, [FromQuery] AuditOperation? operation, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        if (!string.Equals(currentCompany.Role, "Admin", StringComparison.Ordinal))
            return Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Sin permiso",
                detail: "El rastro de auditoría solo lo puede leer un administrador de la empresa.");

        var (validatedPage, validatedPageSize) = PaginationRequest.Validate(page, pageSize);

        var (items, totalItems) = await auditTrailQuery.ListAsync(
            currentCompany.CompanyId, entry, operation, from, to, validatedPage, validatedPageSize, cancellationToken);

        return Ok(new PagedResult<AuditTrailEntryDto>(items, validatedPage, validatedPageSize, totalItems));
    }
}
