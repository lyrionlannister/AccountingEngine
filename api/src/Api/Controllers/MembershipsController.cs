using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Auth.Services;
using Companies.Domain.Enums;
using Companies.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared;

namespace Api.Controllers;

[ApiController]
[Authorize]
[Tags("Memberships")]
[Route("api/companies/{companyPublicId:guid}/memberships")]
public sealed class MembershipsController(
    ICurrentCompanyContext currentCompany,
    ManageMembershipsService memberships,
    ISessionStore sessions) : ControllerBase
{
    public sealed record AddMembershipBody(
        [Required] [EmailAddress] [MaxLength(320)] string Email,
        [Required] CompanyMembershipRole Role);

    public sealed record ChangeRoleBody([Required] CompanyMembershipRole Role);

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<MembershipAdminDto>>> List(CancellationToken cancellationToken) =>
        Ok(await memberships.ListAsync(UserIdFromToken(), currentCompany.CompanyId, cancellationToken));

    [HttpPost]
    public async Task<ActionResult<MembershipAdminDto>> Add(
        [FromBody] AddMembershipBody body, CancellationToken cancellationToken)
    {
        var dto = await memberships.AddByEmailAsync(
            UserIdFromToken(), currentCompany.CompanyId, body.Email, body.Role, RemoteIp(), cancellationToken);
        return StatusCode(StatusCodes.Status201Created, dto);
    }

    [HttpPatch("{membershipPublicId:guid}/role")]
    public async Task<IActionResult> ChangeRole(
        Guid membershipPublicId, [FromBody] ChangeRoleBody body, CancellationToken cancellationToken)
    {
        var targetUserId = await memberships.ChangeRoleAsync(
            UserIdFromToken(), currentCompany.CompanyId, membershipPublicId, body.Role, RemoteIp(), cancellationToken);
        // El nuevo rol aplica desde el próximo login: cerrar sesiones del afectado.
        await sessions.RevokeAllAsync(targetUserId, cancellationToken);
        return NoContent();
    }

    [HttpDelete("{membershipPublicId:guid}")]
    public async Task<IActionResult> Revoke(Guid membershipPublicId, CancellationToken cancellationToken)
    {
        var targetUserId = await memberships.RevokeAsync(
            UserIdFromToken(), currentCompany.CompanyId, membershipPublicId, RemoteIp(), cancellationToken);
        await sessions.RevokeAllAsync(targetUserId, cancellationToken);
        return NoContent();
    }

    private long UserIdFromToken() => long.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);

    private string? RemoteIp() => HttpContext.Connection.RemoteIpAddress?.ToString();
}
