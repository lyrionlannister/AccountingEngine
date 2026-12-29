namespace Accounting.Ai.Mcp;

/// <summary>
/// Configuración del servidor MCP externo (sección <c>Ai:Mcp</c>). Apagado
/// por defecto: sin <c>Ai__Mcp__Enabled=true</c> en el entorno del servidor
/// el endpoint responde 404 y ni siquiera valida credenciales, para no dar
/// un oráculo de tokens válidos con la función apagada. Encenderlo es una
/// decisión de despliegue, no de cada empresa.
/// </summary>
public sealed class McpOptions
{
    public const string SectionName = "Ai:Mcp";

    /// <summary>Interruptor general. Default reversible: apagado.</summary>
    public bool Enabled { get; set; }

    /// <summary>Bytes máximos del cuerpo JSON-RPC de una llamada (default reversible: 32768).</summary>
    public int MaxRequestBytes { get; set; } = 32_768;

    /// <summary>Llamadas por minuto por credencial, además del límite global por IP (default reversible: 60).</summary>
    public int RequestsPerMinutePerCredential { get; set; } = 60;

    /// <summary>Credenciales activas máximas por usuario y empresa (default reversible: 5).</summary>
    public int MaxActiveCredentialsPerUser { get; set; } = 5;

    /// <summary>Vencimiento por defecto de una credencial nueva, en días (default reversible: 90).</summary>
    public int DefaultCredentialExpiryDays { get; set; } = 90;

    /// <summary>Techo duro del vencimiento que puede pedir quien crea la credencial (default reversible: 365).</summary>
    public int MaxCredentialExpiryDays { get; set; } = 365;

    // Valores de configuración fuera de rango se acotan a algo seguro en vez
    // de apagar los límites: un 0 o un negativo nunca significa «sin límite».
    public int EffectiveMaxRequestBytes => Math.Clamp(MaxRequestBytes, 1_024, 262_144);
    public int EffectiveRequestsPerMinute => Math.Clamp(RequestsPerMinutePerCredential, 1, 600);
    public int EffectiveMaxActiveCredentials => Math.Clamp(MaxActiveCredentialsPerUser, 1, 50);
    public int EffectiveMaxExpiryDays => Math.Clamp(MaxCredentialExpiryDays, 1, 730);
    public int EffectiveDefaultExpiryDays =>
        Math.Clamp(DefaultCredentialExpiryDays, 1, EffectiveMaxExpiryDays);
}
