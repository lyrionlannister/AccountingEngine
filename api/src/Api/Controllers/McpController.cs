using System.Text;
using Accounting.Ai.Mcp;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Api.Controllers;

/// <summary>
/// Servidor MCP externo (Streamable HTTP sin estado): un solo POST JSON-RPC
/// 2.0 con <c>initialize</c>, <c>ping</c>, <c>tools/list</c> y
/// <c>tools/call</c> sobre las herramientas internas del agente.
///
/// Es anónimo para el esquema de sesión a propósito: se autentica con su
/// propia credencial revocable (<c>Authorization: Bearer esq_mcp_…</c>),
/// atada a una empresa y un usuario, y la cookie/JWT de sesión nunca sirve
/// aquí (SessionValidationMiddleware además limpia el usuario en endpoints
/// anónimos). Apagado por configuración responde 404. Sin SSE ni sesiones
/// MCP: GET y DELETE responden 405, como permite el protocolo.
/// </summary>
[ApiController]
[AllowAnonymous]
[Tags("Mcp")]
[Route("api/mcp")]
public sealed class McpController(McpGatewayService gateway, IOptions<McpOptions> options) : ControllerBase
{
    [HttpPost]
    [EnableRateLimiting("mcp")]
    public async Task<IActionResult> Post(CancellationToken ct)
    {
        if (!Request.HasJsonContentType())
            return StatusCode(StatusCodes.Status415UnsupportedMediaType);

        var body = await ReadBodyWithLimitAsync(options.Value.EffectiveMaxRequestBytes, ct);
        if (body is null)
            return StatusCode(StatusCodes.Status413PayloadTooLarge);

        var result = await gateway.HandleAsync(
            Request.Headers.Authorization.ToString(),
            Request.Headers["MCP-Protocol-Version"].ToString(),
            body, ct);

        if (result.StatusCode == StatusCodes.Status401Unauthorized)
            Response.Headers.WWWAuthenticate = "Bearer realm=\"esquadra-mcp\"";
        if (result.RetryAfterSeconds is { } retryAfter)
            Response.Headers.RetryAfter = retryAfter.ToString();

        if (result.Body is null)
            return StatusCode(result.StatusCode);
        Response.StatusCode = result.StatusCode;
        return Content(result.Body, "application/json", Encoding.UTF8);
    }

    /// <summary>Sin stream SSE del servidor al cliente en esta versión: 405, como fija el protocolo.</summary>
    [HttpGet]
    [HttpDelete]
    public IActionResult NotSupported() => StatusCode(StatusCodes.Status405MethodNotAllowed);

    /// <summary>Lee el cuerpo con tope duro; null si se pasa, sin cargar el exceso en memoria.</summary>
    private async Task<string?> ReadBodyWithLimitAsync(int maxBytes, CancellationToken ct)
    {
        if (Request.ContentLength is { } declared && declared > maxBytes)
            return null;

        var buffer = new byte[8192];
        using var stream = new MemoryStream();
        int read;
        while ((read = await Request.Body.ReadAsync(buffer, ct)) > 0)
        {
            if (stream.Length + read > maxBytes)
                return null;
            stream.Write(buffer, 0, read);
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
