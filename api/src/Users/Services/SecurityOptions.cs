using Microsoft.Extensions.Configuration;

namespace Users.Services;

/// <summary>
/// Defaults seguros según entorno: en producción la verificación de correo
/// y el MFA para administradores son obligatorios salvo que se desactiven
/// explícitamente por configuración; en desarrollo quedan apagados para no
/// bloquear el flujo local sin proveedor de correo.
/// </summary>
public static class SecurityOptions
{
    public static bool IsProduction(IConfiguration? configuration) =>
        string.Equals(configuration?["ASPNETCORE_ENVIRONMENT"], "Production", StringComparison.OrdinalIgnoreCase);

    public static bool RequireEmailVerification(IConfiguration? configuration) =>
        ParseFlag(configuration, "Registration:RequireEmailVerification") ?? IsProduction(configuration);

    public static bool RequireMfaForAdmins(IConfiguration? configuration) =>
        ParseFlag(configuration, "Mfa:RequireForAdmins") ?? IsProduction(configuration);

    public static bool BindSessionToIp(IConfiguration? configuration) =>
        ParseFlag(configuration, "Session:BindIp") ?? IsProduction(configuration);

    private static bool? ParseFlag(IConfiguration? configuration, string key) =>
        bool.TryParse(configuration?[key], out var value) ? value : null;
}
