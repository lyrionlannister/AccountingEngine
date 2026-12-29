using Accounting.DTOs;
using Accounting.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared;

namespace Api.Controllers;

/// <summary>
/// Buscador global (Ctrl+K) de la empresa activa: una sola llamada devuelve coincidencias agrupadas de
/// comprobantes, cuentas del plan (PUC en Colombia), terceros y facturas. Lectura para cualquier rol de la
/// empresa; la empresa sale del contexto validado por membresía, nunca del cuerpo de la petición. El límite
/// es por grupo y se acota en el servicio; un texto demasiado corto devuelve los grupos vacíos.
/// </summary>
[ApiController]
[Authorize]
[Tags("Search")]
[Route("api/companies/{companyPublicId:guid}/search")]
public sealed class GlobalSearchController(
    ICurrentCompanyContext currentCompany, GlobalSearchQueryService search) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<GlobalSearchResultDto>> Get(
        [FromQuery] string? q, [FromQuery] int? limit, CancellationToken cancellationToken) =>
        Ok(await search.SearchAsync(currentCompany.CompanyId, q, limit, cancellationToken));
}
