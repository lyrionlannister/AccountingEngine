using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Api.Contracts;
using Companies.DTOs;
using Companies.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

[ApiController]
[Authorize]
[Tags("Companies")]
[Route("api/companies")]
public sealed class CompaniesController(CompaniesQueryService companies) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<CompanyMembershipDto>>> GetMine(
        [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        var (validatedPage, validatedPageSize) = PaginationRequest.Validate(page, pageSize);

        var all = await companies.GetMyMembershipsAsync(UserIdFromToken(), cancellationToken);
        var items = all.Skip((validatedPage - 1) * validatedPageSize).Take(validatedPageSize).ToList();

        return Ok(new PagedResult<CompanyMembershipDto>(items, validatedPage, validatedPageSize, all.Count));
    }

    [HttpGet("{companyPublicId:guid}")]
    public async Task<ActionResult<CompanyDto>> GetByPublicId(Guid companyPublicId, CancellationToken cancellationToken)
    {
        var dto = await companies.GetByPublicIdForUserAsync(UserIdFromToken(), companyPublicId, cancellationToken);
        return dto is null ? NotFoundProblem() : Ok(dto);
    }

    private long UserIdFromToken() => long.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    private ObjectResult NotFoundProblem() => new(new ProblemDetails
    {
        Status = StatusCodes.Status404NotFound,
        Title = "Empresa no encontrada"
    })
    {
        StatusCode = StatusCodes.Status404NotFound
    };
}
