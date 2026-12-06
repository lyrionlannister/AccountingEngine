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
        [Required(ErrorMessage = "El código de moneda es obligatorio.")]
        [StringLength(3, MinimumLength = 3, ErrorMessage = "El código de moneda debe tener 3 letras.")]
        string CurrencyCode,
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
        for (var i = 0; i < body.Lines.Count; i++)
        {
            var line = body.Lines[i];
            if ((line.DebitAmount > 0) == (line.CreditAmount > 0))
                ModelState.AddModelError($"lines[{i}]", "Indica un importe mayor que cero en el débito o en el crédito, no en ambos.");
        }
        if (body.Lines.GroupBy(l => l.AccountPublicId).Any(g => g.Count() > 1))
            ModelState.AddModelError(nameof(body.Lines), "Cada cuenta puede aparecer una sola vez en la apertura.");
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var created = await openingBalances.CreateAsync(currentCompany.CompanyId, new CreateOpeningRequest(
            body.AccountingPeriodPublicId!.Value, body.CurrencyCode,
            body.Lines.Select(l => new OpeningLineRequest(l.AccountPublicId!.Value, l.DebitAmount, l.CreditAmount)).ToList(),
            User.FindFirstValue(JwtRegisteredClaimNames.Sub)!), cancellationToken);

        return StatusCode(StatusCodes.Status201Created, created);
    }
}
