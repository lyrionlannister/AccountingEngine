using Accounting.DTOs;
using Accounting.Services;
using Api.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

[ApiController]
[Authorize]
[Tags("Currencies")]
[Route("api/currencies")]
public sealed class CurrenciesController(ListCurrenciesService listCurrencies) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<CurrencyDto>>> Get(
        [FromQuery] bool? isActive, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        var (validatedPage, validatedPageSize) = PaginationRequest.Validate(page, pageSize);

        var (items, totalItems) = await listCurrencies.ListAsync(isActive, validatedPage, validatedPageSize, cancellationToken);

        return Ok(new PagedResult<CurrencyDto>(items, validatedPage, validatedPageSize, totalItems));
    }
}
