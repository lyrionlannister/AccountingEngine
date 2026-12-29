using Accounting.DTOs;
using Accounting.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared;

namespace Api.Controllers;

/// <summary>
/// Panel del día de la empresa activa en una sola llamada: período abierto actual, saldos héroe, tareas
/// derivadas de pendientes reales, recordatorios próximos, avisos y serie mensual ingresos/gastos.
/// Lectura para cualquier rol de la empresa; la empresa sale del contexto validado por membresía, nunca del
/// cuerpo de la petición.
/// </summary>
[ApiController]
[Authorize]
[Tags("Dashboard")]
[Route("api/companies/{companyPublicId:guid}/dashboard")]
public sealed class DashboardController(
    ICurrentCompanyContext currentCompany, DashboardTodayQueryService dashboard) : ControllerBase
{
    [HttpGet("today")]
    public async Task<ActionResult<DashboardTodayDto>> Today(CancellationToken cancellationToken) =>
        Ok(await dashboard.GetAsync(currentCompany.CompanyId, cancellationToken));
}
