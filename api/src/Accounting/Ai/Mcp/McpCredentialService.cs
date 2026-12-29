using Accounting.Domain.Ai;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Shared;

namespace Accounting.Ai.Mcp;

/// <summary>
/// Gestión de credenciales MCP desde la app, con sesión normal y empresa
/// activa resuelta por membresía. Cada quien crea y revoca las suyas; un
/// Admin además puede revocar cualquiera de su empresa (p. ej. la de alguien
/// que salió), pero ni Admin ve el token de otra persona: el token en claro
/// existe solo en la respuesta de creación. Crear una credencial no enciende
/// el servidor MCP: eso es configuración del despliegue y, apagado, el
/// endpoint rechaza todo aunque la credencial sea válida.
/// </summary>
public sealed class McpCredentialService(
    IMcpCredentialRepository credentials,
    ICurrentCompanyContext currentCompany,
    IOptions<McpOptions> options,
    TimeProvider timeProvider,
    ILogger<McpCredentialService>? logger = null)
{
    private McpOptions Options => options.Value;

    public async Task<IReadOnlyList<McpCredentialDto>> ListMineAsync(CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        var mine = await credentials.ListForUserAsync(
            currentCompany.CompanyId, currentCompany.UserId, ct);
        return mine.Select(c => ToDto(c, now)).ToList();
    }

    public async Task<CreatedMcpCredentialDto> CreateAsync(
        string? name, string? scopeText, int? expiryDays, CancellationToken ct)
    {
        var cleanName = name?.Trim();
        if (string.IsNullOrEmpty(cleanName) || cleanName.Length > 80)
            throw new McpCredentialValidationException(
                "Ponle un nombre a la credencial (máximo 80 caracteres) para reconocerla al revocarla.");
        if (!McpCredentialScopes.TryParse(scopeText, out var scope))
            throw new McpCredentialValidationException(
                $"El alcance debe ser '{McpCredentialScopes.Read}' o '{McpCredentialScopes.ReadAndPropose}'.");
        // Menor privilegio: quien no puede proponer escrituras en pantalla
        // (Viewer) tampoco crea una credencial que proponga por fuera.
        if (scope == McpCredentialScope.ReadAndPropose && currentCompany.Role == "Viewer")
            throw new McpCredentialValidationException(
                "Tu rol en esta empresa es de solo lectura: la credencial solo puede ser de lectura.");

        var days = expiryDays ?? Options.EffectiveDefaultExpiryDays;
        if (days < 1 || days > Options.EffectiveMaxExpiryDays)
            throw new McpCredentialValidationException(
                $"El vencimiento debe estar entre 1 y {Options.EffectiveMaxExpiryDays} días.");

        var now = timeProvider.GetUtcNow();
        var active = await credentials.CountActiveAsync(
            currentCompany.CompanyId, currentCompany.UserId, now, ct);
        if (active >= Options.EffectiveMaxActiveCredentials)
            throw new McpCredentialValidationException(
                $"Ya tienes {active} credenciales MCP activas en esta empresa. " +
                "Revoca una antes de crear otra.");

        var token = McpToken.Generate();
        var credential = McpCredential.Create(
            currentCompany.CompanyId, currentCompany.UserId, cleanName,
            McpToken.VisiblePrefixOf(token), McpToken.Hash(token),
            scope, now, now.AddDays(days));
        await credentials.AddAsync(credential, ct);

        // Auditoría sin el token: quién creó qué alcance en qué empresa.
        logger?.LogInformation(
            "Credencial MCP {CredentialPublicId} creada en empresa {CompanyId} por usuario {UserId}: " +
            "alcance {Scope}, vence {ExpiresAt}",
            credential.PublicId, credential.CompanyId, credential.UserId, scope, credential.ExpiresAt);
        return new CreatedMcpCredentialDto(ToDto(credential, now), token);
    }

    public async Task RevokeAsync(Guid publicId, CancellationToken ct)
    {
        var credential = await credentials.FindForUserAsync(
            currentCompany.CompanyId, currentCompany.UserId, publicId, ct);
        if (credential is null && currentCompany.Role == "Admin")
            credential = await credentials.FindInCompanyAsync(currentCompany.CompanyId, publicId, ct);
        if (credential is null)
            throw new McpCredentialNotFoundException();

        credential.Revoke(currentCompany.UserId, timeProvider.GetUtcNow());
        await credentials.SaveAsync(ct);
        logger?.LogInformation(
            "Credencial MCP {CredentialPublicId} revocada en empresa {CompanyId} por usuario {UserId}",
            credential.PublicId, credential.CompanyId, currentCompany.UserId);
    }

    private static McpCredentialDto ToDto(McpCredential credential, DateTimeOffset now) => new(
        credential.PublicId,
        credential.Name,
        credential.TokenPrefix,
        McpCredentialScopes.ToText(credential.Scope),
        credential.CreatedAt,
        credential.ExpiresAt,
        credential.RevokedAt,
        credential.LastUsedAt,
        credential.IsUsableAt(now));
}
