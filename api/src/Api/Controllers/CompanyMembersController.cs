using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Api.Security;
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
[Tags("Company Members")]
[Route("api/companies/{companyPublicId:guid}/members")]
public sealed class CompanyMembersController(CompanyMembersService members, ICurrentCompanyContext currentCompany) : ControllerBase
{
    public sealed record AddMemberBody(
        [Required(ErrorMessage = "El correo es obligatorio.")]
        [EmailAddress(ErrorMessage = "El correo no tiene un formato válido.")]
        string Email,
        [Required(ErrorMessage = "El rol es obligatorio.")]
        [RegularExpression("^(Admin|Accountant|Viewer)$", ErrorMessage = "El rol debe ser Admin, Accountant o Viewer.")]
        string Role);

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CompanyMemberDto>>> List(CancellationToken cancellationToken) =>
        Ok(await members.ListAsync(currentCompany, cancellationToken));

    [HttpPost]
    public async Task<ActionResult<CompanyMemberDto>> Add([FromBody] AddMemberBody body, CancellationToken cancellationToken)
    {
        var added = await members.AddAsync(
            currentCompany,
            new AddCompanyMemberRequest(UserId(), body.Email, Enum.Parse<CompanyMembershipRole>(body.Role), ClientIp.From(HttpContext)),
            cancellationToken);

        return StatusCode(StatusCodes.Status201Created, added);
    }

    private long UserId() => long.Parse(User.FindFirstValue(JwtRegisteredClaimNames.Sub)!);
}
