namespace Accounting.Ai;

/// <summary>
/// Configuración del agente de IA (sección <c>Ai</c>). Proveedor, modelo y
/// claves viven en el entorno del servidor, nunca en código ni en el repo:
/// Ai__Provider, Ai__OpenAi__ApiKey, Ai__Anthropic__ApiKey, etc. Sin proveedor
/// o sin clave el agente falla cerrado; el resto de EsQuadra funciona igual.
/// </summary>
public sealed class LlmOptions
{
    public const string SectionName = "Ai";

    /// <summary>Proveedor activo: openai | anthropic. Vacío = agente deshabilitado (falla cerrado al usarlo).</summary>
    public string? Provider { get; set; }

    /// <summary>Timeout por llamada al proveedor, en segundos (default reversible: 60).</summary>
    public double TimeoutSeconds { get; set; } = 60;

    public LlmProviderOptions OpenAi { get; set; } = new();
    public LlmProviderOptions Anthropic { get; set; } = new();
}

/// <summary>
/// Conexión de un proveedor. La clave es de la plataforma (Innoval), no de cada
/// empresa, y la dirección base solo la fija el servidor: ningún cliente la
/// elige, para que la clave no salga hacia otro destino.
/// </summary>
public sealed class LlmProviderOptions
{
    public string? ApiKey { get; set; }

    /// <summary>Modelo a usar; vacío usa el modelo por defecto del adaptador.</summary>
    public string? Model { get; set; }

    /// <summary>
    /// Dirección base opcional (proxy corporativo o puerta compatible). Vacío usa
    /// la oficial del proveedor. Solo se fija por entorno del servidor.
    /// </summary>
    public string? BaseUrl { get; set; }

    /// <summary>Ajuste de capacidad si se cambia el modelo; vacío usa lo declarado por el adaptador.</summary>
    public int? MaxContextTokens { get; set; }

    /// <summary>Ajuste de capacidad si se cambia el modelo; vacío usa lo declarado por el adaptador.</summary>
    public int? MaxOutputTokens { get; set; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);

    /// <summary>Falla cerrado: sin clave no se llama al proveedor ni se finge una respuesta.</summary>
    public void RequireConfigured(string providerKey, string environmentVariable)
    {
        if (!IsConfigured)
            throw new LlmNotConfiguredException(
                $"El proveedor de IA '{providerKey}' no está configurado: falta {environmentVariable} en el entorno del servidor.");
    }
}
