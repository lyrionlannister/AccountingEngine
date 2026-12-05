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
    public sealed record CreateOpeningBalanceBody(
        [Required(ErrorMessage = "El período contable es obligatorio.")] Guid? AccountingPeriodPublicId,
        [Required(ErrorMessage = "La cuenta es obligatoria.")] Guid? AccountPublicId,
        [Required(ErrorMessage = "El código de moneda es obligatorio.")]
        [StringLength(3, MinimumLength = 3, ErrorMessage = "El código de moneda debe tener 3 letras.")]
        string CurrencyCode,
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

    /// <summary>Alta del saldo inicial de una cuenta en un período abierto. Solo rol Admin.</summary>
    [HttpPost]
    public async Task<ActionResult<OpeningBalanceDto>> Post([FromBody] CreateOpeningBalanceBody body, CancellationToken cancellationToken)
    {
        if ((body.DebitAmount > 0) == (body.CreditAmount > 0))
        {
            ModelState.AddModelError(nameof(body.DebitAmount), "Indica un importe mayor que cero en el débito o en el crédito, no en ambos.");
            return ValidationProblem(ModelState);
        }

        var dto = await openingBalances.CreateAsync(currentCompany.CompanyId, new CreateOpeningBalanceRequest(
            body.AccountingPeriodPublicId!.Value, body.AccountPublicId!.Value, body.CurrencyCode,
            body.DebitAmount, body.CreditAmount, User.FindFirstValue(JwtRegisteredClaimNames.Sub)!), cancellationToken);

        return StatusCode(StatusCodes.Status201Created, dto);
    }
}
