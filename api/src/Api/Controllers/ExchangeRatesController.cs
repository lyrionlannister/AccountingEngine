using Accounting.Models;
using Accounting.Services;
using Api.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

[ApiController]
[Authorize]
[Tags("Exchange Rates")]
[Route("api/exchange-rates")]
public sealed class ExchangeRatesController(ListExchangeRatesService listExchangeRates) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<ExchangeRateListItem>>> Get(
        [FromQuery] string? from, [FromQuery] string? to, [FromQuery] DateOnly? date,
        [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        var (validatedPage, validatedPageSize) = PaginationRequest.Validate(page, pageSize);

        var (items, totalItems) = await listExchangeRates.ListAsync(from, to, date, validatedPage, validatedPageSize, cancellationToken);

        return Ok(new PagedResult<ExchangeRateListItem>(items, validatedPage, validatedPageSize, totalItems));
    }
}
