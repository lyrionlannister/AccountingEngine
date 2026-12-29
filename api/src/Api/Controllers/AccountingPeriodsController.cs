using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Services;
using Api.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Shared;

namespace Api.Controllers;

[ApiController]
[Authorize]
[Tags("Accounting Periods")]
[Route("api/companies/{companyPublicId:guid}/accounting-periods")]
public sealed class AccountingPeriodsController(
    ICurrentCompanyContext currentCompany,
    IAccountingPeriodRepository accountingPeriods,
    CloseAccountingPeriodService closePeriod,
    RequestPeriodReopenService requestReopen,
    AccountingPeriodsService accountingPeriodsQuery,
    PeriodCloseChecklistService closeChecklist) : ControllerBase
{
    public sealed record RequestReopenBody(
        [Required(ErrorMessage = "El motivo es obligatorio.")][MaxLength(1000)] string Reason);

    [HttpGet]
    public async Task<ActionResult<PagedResult<AccountingPeriodDto>>> Get(
        [FromQuery] PeriodStatus? status, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        var (validatedPage, validatedPageSize) = PaginationRequest.Validate(page, pageSize);

        var (items, totalItems) = await accountingPeriodsQuery.ListAsync(
            currentCompany.CompanyId, status, validatedPage, validatedPageSize, cancellationToken);

        return Ok(new PagedResult<AccountingPeriodDto>(items, validatedPage, validatedPageSize, totalItems));
    }

    [HttpGet("{publicId:guid}")]
    public async Task<ActionResult<AccountingPeriodDto>> GetByPublicId(Guid publicId, CancellationToken cancellationToken)
    {
        var dto = await accountingPeriodsQuery.GetByPublicIdAsync(currentCompany.CompanyId, publicId, cancellationToken);
        return dto is null ? NotFoundProblem() : Ok(dto);
    }

    public sealed record CreateAccountingPeriodBody(
        [Required(ErrorMessage = "El nombre es obligatorio.")]
        [MaxLength(100, ErrorMessage = "El nombre admite como máximo 100 caracteres.")]
        string Name,
        [Required(ErrorMessage = "La fecha de inicio es obligatoria.")] DateOnly? StartDate,
        [Required(ErrorMessage = "La fecha de fin es obligatoria.")] DateOnly? EndDate);

    /// <summary>Alta de un período contable abierto. Solo rol Admin. No puede solaparse con otro período de la empresa.</summary>
    [HttpPost]
    public async Task<ActionResult<AccountingPeriodDto>> Post(
        Guid companyPublicId, [FromBody] CreateAccountingPeriodBody body, CancellationToken cancellationToken)
    {
        if (body.EndDate <= body.StartDate)
        {
            ModelState.AddModelError(nameof(body.EndDate), "La fecha de fin debe ser posterior a la fecha de inicio.");
            return ValidationProblem(ModelState);
        }

        var dto = await accountingPeriodsQuery.CreateAsync(currentCompany.CompanyId,
            new CreateAccountingPeriodRequest(body.Name, body.StartDate!.Value, body.EndDate!.Value, ActorFromToken()), cancellationToken);

        return CreatedAtAction(nameof(GetByPublicId), new { companyPublicId, publicId = dto.PublicId }, dto);
    }

    /// <summary>
    /// Checklist guiado previo al cierre: precondiciones bloqueantes (las mismas del cierre) y avisos
    /// (borradores descuadrados, facturas en borrador o rechazadas del rango, reaperturas pendientes).
    /// </summary>
    [HttpGet("{publicId:guid}/close-checklist")]
    public async Task<ActionResult<PeriodCloseChecklistDto>> CloseChecklist(Guid publicId, CancellationToken cancellationToken)
    {
        var dto = await closeChecklist.GetAsync(currentCompany.CompanyId, publicId, cancellationToken);
        return dto is null ? NotFoundProblem() : Ok(dto);
    }

    [HttpPost("{publicId:guid}/closure")]
    [EnableRateLimiting("expensive")]
    public async Task<ActionResult<AccountingPeriodResult>> Close(Guid publicId, CancellationToken cancellationToken)
    {
        var companyId = currentCompany.CompanyId;

        var period = await accountingPeriods.FindByPublicIdAsync(companyId, publicId, cancellationToken);
        if (period is null)
            return NotFoundProblem();

        var result = await closePeriod.CloseAsync(
            new CloseAccountingPeriodRequest(companyId, period.Id, ActorFromToken()), cancellationToken);
        return Ok(result);
    }

    [HttpPost("{publicId:guid}/reopen-requests")]
    public async Task<ActionResult<PeriodReopenRequestResult>> RequestReopen(Guid publicId, [FromBody] RequestReopenBody body, CancellationToken cancellationToken)
    {
        var companyId = currentCompany.CompanyId;

        var period = await accountingPeriods.FindByPublicIdAsync(companyId, publicId, cancellationToken);
        if (period is null)
            return NotFoundProblem();

        var result = await requestReopen.RequestAsync(
            new RequestPeriodReopenRequest(companyId, period.Id, body.Reason, ActorFromToken()), cancellationToken);
        return Created(string.Empty, result);
    }

    private string ActorFromToken() => User.FindFirstValue(JwtRegisteredClaimNames.Sub)!;

    private ObjectResult NotFoundProblem() => new(new ProblemDetails
    {
        Status = StatusCodes.Status404NotFound,
        Title = "Período contable no encontrado"
    })
    {
        StatusCode = StatusCodes.Status404NotFound
    };
}
