using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Accounting.DTOs;
using Accounting.Services;
using Api.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared;

namespace Api.Controllers;

[ApiController]
[Authorize]
[Tags("Opening Balances")]
[Route("api/companies/{companyPublicId:guid}/opening-balances")]
public sealed class OpeningBalancesController(
    ICurrentCompanyContext currentCompany,
    IAccountingPeriodRepository accountingPeriods,
    OpeningBalancesService openingBalances) : ControllerBase
{
    public sealed record CreateOpeningBody(
        [Required(ErrorMessage = "El período contable es obligatorio.")] Guid? AccountingPeriodPublicId,
        // Se normaliza en el servicio (trim + mayúsculas) y debe ser la moneda base de la empresa.
        [Required(ErrorMessage = "El código de moneda es obligatorio.")]
        string CurrencyCode,
        [Required(ErrorMessage = "Las líneas de la apertura son obligatorias.")]
        [MinLength(1, ErrorMessage = "La apertura necesita al menos una línea.")]
        [MaxLength(5000, ErrorMessage = "La apertura admite hasta 5000 líneas.")]
        IReadOnlyList<OpeningLineBody> Lines);

    public sealed record CorrectOpeningBody(
        [Required(ErrorMessage = "El período contable es obligatorio.")] Guid? AccountingPeriodPublicId,
        [Required(ErrorMessage = "El código de moneda es obligatorio.")] string CurrencyCode,
        [Required(ErrorMessage = "El motivo de la corrección es obligatorio.")]
        [MaxLength(1000, ErrorMessage = "El motivo admite como máximo 1000 caracteres.")]
        string Reason,
        [Required(ErrorMessage = "Las líneas de la apertura son obligatorias.")]
        [MinLength(1, ErrorMessage = "La apertura necesita al menos una línea.")]
        [MaxLength(5000, ErrorMessage = "La apertura admite hasta 5000 líneas.")]
        IReadOnlyList<OpeningLineBody> Lines);

    public sealed record OpeningLineBody(
        [Required(ErrorMessage = "La cuenta es obligatoria.")] Guid? AccountPublicId,
        [Range(typeof(decimal), "0", "9999999999999999.99", ErrorMessage = "El débito no puede ser negativo.")] decimal DebitAmount,
        [Range(typeof(decimal), "0", "9999999999999999.99", ErrorMessage = "El crédito no puede ser negativo.")] decimal CreditAmount);

    /// <summary>Saldos iniciales de un período, ordenados por código de cuenta.</summary>
    /// <param name="period">PublicId del período (obligatorio).</param>
    [HttpGet]
    public async Task<ActionResult<PagedResult<OpeningBalanceDto>>> Get(
        [FromQuery] Guid period, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        var (validatedPage, validatedPageSize) = PaginationRequest.Validate(page, pageSize);
        var companyId = currentCompany.CompanyId;

        var accountingPeriod = await accountingPeriods.FindByPublicIdAsync(companyId, period, cancellationToken);
        if (accountingPeriod is null)
            return NotFound(new ProblemDetails { Status = StatusCodes.Status404NotFound, Title = "Período contable no encontrado" });

        var (items, totalItems) = await openingBalances.ListByPeriodAsync(
            companyId, accountingPeriod, validatedPage, validatedPageSize, cancellationToken);

        return Ok(new PagedResult<OpeningBalanceDto>(items, validatedPage, validatedPageSize, totalItems));
    }

    /// <summary>
    /// Alta de la apertura de la empresa: todos sus saldos iniciales de una vez, en una moneda. Debe cuadrar y se
    /// carga una sola vez por empresa. Solo rol Admin.
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<IReadOnlyList<OpeningBalanceDto>>> Post([FromBody] CreateOpeningBody body, CancellationToken cancellationToken)
    {
        ValidateLines(body.Lines);
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var created = await openingBalances.CreateAsync(currentCompany.CompanyId, new CreateOpeningRequest(
            body.AccountingPeriodPublicId!.Value, body.CurrencyCode,
            body.Lines.Select(l => new OpeningLineRequest(l.AccountPublicId!.Value, l.DebitAmount, l.CreditAmount)).ToList(),
            User.FindFirstValue(JwtRegisteredClaimNames.Sub)!), cancellationToken);

        return StatusCode(StatusCodes.Status201Created, created);
    }

    /// <summary>
    /// Corrección de la apertura ya cargada: reemplaza sus saldos, solo antes de contabilizar el primer asiento
    /// y con motivo obligatorio que queda auditado. Solo rol Admin.
    /// </summary>
    [HttpPut]
    public async Task<ActionResult<IReadOnlyList<OpeningBalanceDto>>> Put([FromBody] CorrectOpeningBody body, CancellationToken cancellationToken)
    {
        ValidateLines(body.Lines);
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var corrected = await openingBalances.CorrectAsync(currentCompany.CompanyId, new CorrectOpeningRequest(
            body.AccountingPeriodPublicId!.Value, body.CurrencyCode,
            body.Lines.Select(l => new OpeningLineRequest(l.AccountPublicId!.Value, l.DebitAmount, l.CreditAmount)).ToList(),
            body.Reason,
            User.FindFirstValue(JwtRegisteredClaimNames.Sub)!), cancellationToken);

        return Ok(corrected);
    }

    private void ValidateLines(IReadOnlyList<OpeningLineBody> lines)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if ((line.DebitAmount > 0) == (line.CreditAmount > 0))
                ModelState.AddModelError($"lines[{i}]", "Indica un importe mayor que cero en el débito o en el crédito, no en ambos.");
        }
        if (lines.GroupBy(l => l.AccountPublicId).Any(g => g.Count() > 1))
            ModelState.AddModelError("lines", "Cada cuenta puede aparecer una sola vez en la apertura.");
    }
}
