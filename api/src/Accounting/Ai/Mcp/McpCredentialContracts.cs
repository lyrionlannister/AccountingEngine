using Accounting.Domain.Ai;

namespace Accounting.Ai.Mcp;

/// <summary>
/// Credencial MCP tal como se lista en la app: sin hash y sin token. El
/// prefijo alcanza para reconocerla («la que termina en…» no: la que empieza
/// por <c>esq_mcp_ab12…</c>) sin que sirva para autenticarse.
/// </summary>
public sealed record McpCredentialDto(
    Guid PublicId,
    string Name,
    string TokenPrefix,
    string Scope,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? RevokedAt,
    DateTimeOffset? LastUsedAt,
    bool IsActive);

/// <summary>
/// Respuesta única al crear la credencial: trae el token en claro una sola
/// vez. No se puede volver a consultar; si se pierde, se revoca y se crea
/// otra. Ningún log ni auditoría guarda este valor.
/// </summary>
public sealed record CreatedMcpCredentialDto(McpCredentialDto Credential, string Token);

/// <summary>Datos no válidos al gestionar credenciales MCP (nombre, alcance, vencimiento, cupo).</summary>
public sealed class McpCredentialValidationException(string message) : Exception(message);

/// <summary>La credencial no existe en la empresa activa o no es de quien la pide; no confirma existencia ajena.</summary>
public sealed class McpCredentialNotFoundException()
    : Exception("La credencial MCP no existe o no es tuya en la empresa activa.");

/// <summary>Texto estable del alcance para el contrato HTTP; el enum interno no se expone tal cual.</summary>
public static class McpCredentialScopes
{
    public const string Read = "lectura";
    public const string ReadAndPropose = "lectura_y_propuesta";

    public static string ToText(McpCredentialScope scope) => scope switch
    {
        McpCredentialScope.ReadAndPropose => ReadAndPropose,
        _ => Read
    };

    public static bool TryParse(string? text, out McpCredentialScope scope)
    {
        scope = McpCredentialScope.Read;
        switch (text?.Trim().ToLowerInvariant())
        {
            case Read:
                return true;
            case ReadAndPropose:
                scope = McpCredentialScope.ReadAndPropose;
                return true;
            default:
                return false;
        }
    }
}
