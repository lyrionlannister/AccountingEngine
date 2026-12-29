using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Shared;

namespace Accounting.Ai.Mcp;

/// <summary>Resultado de la puerta MCP: HTTP, cuerpo y, si aplica, segundos para reintentar.</summary>
public sealed record McpGatewayResult(int StatusCode, string? Body, int? RetryAfterSeconds = null);

/// <summary>
/// Puerta de entrada del servidor MCP externo, en orden y sin atajos:
/// apagado por configuración → 404 sin validar nada; tamaño del cuerpo;
/// versión de protocolo declarada en cabecera; credencial propia válida;
/// membresía vigente de ese usuario en esa empresa (rol real, no el de
/// cuando se creó la credencial); límite por credencial; y recién ahí el
/// adaptador JSON-RPC sobre el registro interno. Ninguna falla distingue
/// token inexistente, revocado, vencido o sin membresía: todo es el mismo
/// 401 genérico, para no dar un oráculo.
/// </summary>
public sealed class McpGatewayService(
    IOptions<McpOptions> options,
    McpAuthenticator authenticator,
    ICompanyContextResolver companyResolver,
    McpRateLimiter rateLimiter,
    McpProtocolHandler protocolHandler,
    TimeProvider timeProvider,
    ILogger<McpGatewayService>? logger = null)
{
    private McpOptions Options => options.Value;

    public async Task<McpGatewayResult> HandleAsync(
        string? authorizationHeader, string? protocolVersionHeader, string requestJson, CancellationToken ct)
    {
        if (!Options.Enabled)
            return new McpGatewayResult(404, null);

        if (requestJson.Length > Options.EffectiveMaxRequestBytes)
            return new McpGatewayResult(413, null);

        if (!string.IsNullOrWhiteSpace(protocolVersionHeader)
            && !McpProtocolHandler.SupportedProtocolVersions.Contains(protocolVersionHeader.Trim()))
        {
            return new McpGatewayResult(400, null);
        }

        var identity = await authenticator.AuthenticateAsync(authorizationHeader, ct);
        if (identity is null)
        {
            // Sin datos del token presentado: solo que hubo un intento fallido.
            logger?.LogWarning("Intento MCP rechazado: credencial ausente o no válida");
            return new McpGatewayResult(401, null);
        }

        if (!await companyResolver.TryResolveAsync(identity.UserId, identity.CompanyId, ct))
        {
            logger?.LogWarning(
                "Intento MCP rechazado: credencial {CredentialPublicId} sin membresía vigente en su empresa",
                identity.CredentialPublicId);
            return new McpGatewayResult(401, null);
        }

        if (!rateLimiter.TryAcquire(
                identity.CredentialPublicId, Options.EffectiveRequestsPerMinute,
                timeProvider.GetUtcNow(), out var retryAfterSeconds))
        {
            logger?.LogWarning(
                "MCP limitado por tasa: credencial {CredentialPublicId} en empresa {CompanyId}",
                identity.CredentialPublicId, identity.CompanyId);
            return new McpGatewayResult(429, null, retryAfterSeconds);
        }

        var response = await protocolHandler.HandleAsync(identity, requestJson, ct);
        return new McpGatewayResult(response.StatusCode, response.Body);
    }
}
