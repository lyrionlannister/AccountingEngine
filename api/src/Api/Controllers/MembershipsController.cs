using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Api.Security;
using Auth.Services;
using Companies.Domain.Enums;
using Companies.DTOs;
using Companies.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared;

namespace Api.Controllers;

/// <summary>Miembros de la empresa: solo su admin los gestiona. Un no miembro recibe 404 (CompanyContextFilter).</summary>
[ApiController]
[Authorize]
[Tags("Memberships")]
[Route("api/companies/{companyPublicId:guid}/memberships")]
public sealed class MembershipsController(
    ICurrentCompanyContext currentCompany,
    CompanyMembersService members,
    ISessionStore sessions) : ControllerBase
{
    private const string RolePattern = "^(Admin|Accountant|Viewer)$";
    private const string RoleMessage = "El rol debe ser Admin, Accountant o Viewer.";

    public sealed record InviteMembershipBody(
        [EmailAddress(ErrorMessage = "El correo no tiene un formato válido.")]
        [MaxLength(320, ErrorMessage = "El correo admite como máximo 320 caracteres.")]
        string? Email,
        Guid? UserPublicId,
        [Required(ErrorMessage = "El rol es obligatorio.")]
        [RegularExpression(RolePattern, ErrorMessage = RoleMessage)]
        string Role);

    public sealed record ChangeRoleBody(
        [Required(ErrorMessage = "El rol es obligatorio.")]
        [RegularExpression(RolePattern, ErrorMessage = RoleMessage)]
        string Role);

    /// <summary>Miembros activos de la empresa. Solo rol Admin.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CompanyMemberDto>>> List(CancellationToken cancellationToken) =>
        Ok(await members.ListAsync(currentCompany, cancellationToken));

    /// <summary>
    /// Agrega a la empresa a un usuario ya registrado, por correo o por su PublicId, con el rol indicado.
    /// Solo rol Admin. Si ya era miembro activo responde 409; si su membresía estaba revocada, la reactiva.
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<CompanyMemberDto>> Add(
        [FromBody] InviteMembershipBody body, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(body.Email) && body.UserPublicId is null)
        {
            ModelState.AddModelError(nameof(body.Email), "Indica el correo o el identificador del usuario a invitar.");
            return ValidationProblem(ModelState);
        }

        var added = await members.AddAsync(
            currentCompany,
            new AddCompanyMemberRequest(
                UserIdFromToken(), body.Email, Enum.Parse<CompanyMembershipRole>(body.Role),
                ClientIp.From(HttpContext), body.UserPublicId),
            cancellationToken);

        return StatusCode(StatusCodes.Status201Created, added);
    }

    [HttpPatch("{membershipPublicId:guid}/role")]
    public async Task<IActionResult> ChangeRole(
        Guid membershipPublicId, [FromBody] ChangeRoleBody body, CancellationToken cancellationToken)
    {
        var affectedUserId = await members.ChangeRoleAsync(
            currentCompany,
            new ChangeCompanyMemberRoleRequest(
                UserIdFromToken(), membershipPublicId, Enum.Parse<CompanyMembershipRole>(body.Role), ClientIp.From(HttpContext)),
            cancellationToken);
        // El afectado vuelve a entrar para operar con su nuevo rol.
        await sessions.RevokeAllAsync(affectedUserId, cancellationToken);
        return NoContent();
    }

    [HttpDelete("{membershipPublicId:guid}")]
    public async Task<IActionResult> Revoke(Guid membershipPublicId, CancellationToken cancellationToken)
    {
        var affectedUserId = await members.RevokeAsync(
            currentCompany,
            new RevokeCompanyMemberRequest(UserIdFromToken(), membershipPublicId, ClientIp.From(HttpContext)),
            cancellationToken);
        await sessions.RevokeAllAsync(affectedUserId, cancellationToken);
        return NoContent();
    }

    private long UserIdFromToken() => long.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);
}
