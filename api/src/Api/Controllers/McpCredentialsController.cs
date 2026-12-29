using System.ComponentModel.DataAnnotations;
using Accounting.Ai.Mcp;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

/// <summary>
/// Credenciales MCP propias en la empresa activa, con sesión normal: crear
/// (el token se muestra una sola vez), listar las mías y revocar. La empresa
/// sale de la ruta y se resuelve contra la membresía: sin membresía, 404.
/// Un Admin puede revocar una credencial ajena de su empresa, pero nadie ve
/// el token de otra persona.
/// </summary>
[ApiController]
[Authorize]
[Tags("Mcp")]
[Route("api/companies/{companyPublicId:guid}/mcp-credentials")]
public sealed class McpCredentialsController(McpCredentialService credentials) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<McpCredentialDto>>> List(CancellationToken ct) =>
        Ok(await credentials.ListMineAsync(ct));

    /// <summary>Crea la credencial y devuelve el token en claro una única vez.</summary>
    [HttpPost]
    public async Task<ActionResult<CreatedMcpCredentialDto>> Create(
        [FromBody] CreateMcpCredentialBody body, CancellationToken ct) =>
        Ok(await credentials.CreateAsync(body.Name, body.Scope, body.ExpiryDays, ct));

    [HttpDelete("{publicId:guid}")]
    public async Task<IActionResult> Revoke(Guid publicId, CancellationToken ct)
    {
        await credentials.RevokeAsync(publicId, ct);
        return NoContent();
    }

    /// <summary>Alcance: <c>lectura</c> o <c>lectura_y_propuesta</c>. Vencimiento en días, opcional.</summary>
    public sealed record CreateMcpCredentialBody(
        [Required, MaxLength(80)] string Name,
        [Required, MaxLength(30)] string Scope,
        [Range(1, 730)] int? ExpiryDays = null);
}
