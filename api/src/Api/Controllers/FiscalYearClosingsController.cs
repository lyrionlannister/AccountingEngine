using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Accounting.DTOs;
using Accounting.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Shared;

namespace Api.Controllers;

[ApiController]
[Authorize]
[Tags("Fiscal Year Closings")]
[Route("api/companies/{companyPublicId:guid}/fiscal-year-closings")]
public sealed class FiscalYearClosingsController(
    ICurrentCompanyContext currentCompany,
    CloseFiscalYearService fiscalYearClosings) : ControllerBase
{
    public sealed record CloseFiscalYearBody(
        [Required(ErrorMessage = "El año es obligatorio.")]
        [Range(1900, 9999, ErrorMessage = "El año debe estar entre 1900 y 9999.")]
        int? Year,
        [Required(ErrorMessage = "La cuenta de utilidad acumulada es obligatoria.")] Guid? RetainedEarningsAccountPublicId,
        [Required(ErrorMessage = "El tipo de comprobante es obligatorio.")] Guid? VoucherTypePublicId);

    /// <summary>
    /// Cierres de ejercicio de la empresa, del más reciente al más antiguo. Sin paginación: hay como mucho uno por
    /// año.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<FiscalYearClosingDto>>> Get(CancellationToken cancellationToken) =>
        Ok(await fiscalYearClosings.ListAsync(currentCompany.CompanyId, cancellationToken));

    /// <summary>
    /// Cierra un ejercicio (año calendario): lleva a cero ingresos y gastos con una póliza por moneda fechada el 31 de
    /// diciembre, pasa el resultado a la cuenta de utilidad acumulada y cierra el período que termina ese día. Los
    /// demás períodos del año deben estar cerrados. Solo rol Admin.
    /// </summary>
    [HttpPost]
    [EnableRateLimiting("expensive")]
    public async Task<ActionResult<FiscalYearClosingDto>> Post([FromBody] CloseFiscalYearBody body, CancellationToken cancellationToken)
    {
        var dto = await fiscalYearClosings.CloseAsync(currentCompany.CompanyId, new CloseFiscalYearRequest(
            body.Year!.Value, body.RetainedEarningsAccountPublicId!.Value, body.VoucherTypePublicId!.Value,
            User.FindFirstValue(JwtRegisteredClaimNames.Sub)!), cancellationToken);

        return StatusCode(StatusCodes.Status201Created, dto);
    }
}
