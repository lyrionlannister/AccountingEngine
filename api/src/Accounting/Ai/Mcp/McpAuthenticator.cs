using Accounting.Domain.Ai;

namespace Accounting.Ai.Mcp;

/// <summary>
/// Identidad ya autenticada de una llamada MCP: la credencial dice empresa,
/// usuario y alcance. El rol NO viene de aquí: sale de la membresía vigente
/// que resuelve la puerta de entrada, así una credencial vieja no conserva
/// permisos que la persona ya no tiene.
/// </summary>
public sealed record McpIdentity(
    long CredentialId,
    Guid CredentialPublicId,
    long CompanyId,
    long UserId,
    McpCredentialScope Scope);

/// <summary>
/// Autentica el Bearer de un cliente MCP contra las credenciales propias.
/// Solo acepta tokens con la forma <c>esq_mcp_…</c>: una cookie o un JWT de
/// sesión no sirven aquí y ni siquiera llegan a la base de datos, así que
/// este endpoint nunca opera con la sesión de otra persona. Toda falla
/// (forma, inexistente, revocada, vencida) devuelve lo mismo: nada que
/// permita distinguir un token casi válido de uno inventado.
/// </summary>
public sealed class McpAuthenticator(
    IMcpCredentialRepository credentials,
    TimeProvider timeProvider)
{
    /// <summary>Último uso se escribe como máximo una vez por minuto por credencial.</summary>
    private static readonly TimeSpan TouchThrottle = TimeSpan.FromMinutes(1);

    public async Task<McpIdentity?> AuthenticateAsync(string? authorizationHeader, CancellationToken ct)
    {
        var token = BearerToken(authorizationHeader);
        if (!McpToken.HasValidShape(token))
            return null;

        var credential = await credentials.FindByTokenHashAsync(McpToken.Hash(token!), ct);
        var now = timeProvider.GetUtcNow();
        if (credential is null || !credential.IsUsableAt(now))
            return null;

        if (credential.LastUsedAt is null || now - credential.LastUsedAt.Value >= TouchThrottle)
            await credentials.TouchLastUsedAsync(credential.Id, now, ct);

        return new McpIdentity(
            credential.Id, credential.PublicId, credential.CompanyId, credential.UserId, credential.Scope);
    }

    private static string? BearerToken(string? authorizationHeader)
    {
        if (string.IsNullOrWhiteSpace(authorizationHeader))
            return null;
        var parts = authorizationHeader.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 2 && parts[0].Equals("Bearer", StringComparison.OrdinalIgnoreCase)
            ? parts[1].Trim()
            : null;
    }
}
