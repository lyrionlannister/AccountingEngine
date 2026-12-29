using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Accounting.Ai;

/// <summary>
/// Puerto del proveedor de modelo de lenguaje (LLM) del agente de EsQuadra.
/// Interfaz chica a propósito: completar una conversación con herramientas y
/// declarar capacidades como datos. El dominio y el agente hablan con este
/// puerto, nunca con el HTTP ni el SDK de un proveedor: agregar un proveedor
/// es una clase adaptadora nueva más su registro en DI, sin tocar este archivo.
///
/// Streaming: queda fuera de esta primera versión. Meterlo en la interfaz
/// obligaría a cada adaptador a exponer eventos parciales (texto, llamadas a
/// herramienta a medias, uso al final) que hoy ningún consumidor necesita; el
/// chat puede mostrar la respuesta completa. Cuando la experiencia lo pida se
/// agrega como interfaz segregada aparte (p. ej. <c>ILlmStreamingProvider</c>)
/// para que quien no lo soporte no finja implementarlo.
/// </summary>
public interface ILlmProvider
{
    /// <summary>Clave estable del proveedor en configuración: openai, anthropic, fake.</summary>
    string ProviderKey { get; }

    /// <summary>Capacidades declaradas como datos; el agente decide con esto, no probando y fallando.</summary>
    LlmCapabilities Capabilities { get; }

    Task<LlmCompletion> CompleteAsync(LlmCompletionRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// Lo que un proveedor declara soportar. Los límites de tokens corresponden al
/// modelo por defecto del adaptador y se pueden ajustar por configuración si
/// se cambia el modelo (<c>Ai:OpenAi:MaxContextTokens</c>, etc.).
/// </summary>
public sealed record LlmCapabilities(
    bool SupportsTools,
    bool SupportsVision,
    int MaxContextTokens,
    int MaxOutputTokens);

public enum LlmRole
{
    System,
    User,
    Assistant,
    /// <summary>Resultado de una herramienta, ligado a la llamada por <see cref="LlmMessage.ToolCallId"/>.</summary>
    Tool
}

/// <summary>Imagen adjunta a un mensaje de usuario, en base64. Solo viaja si el proveedor declara visión.</summary>
public sealed record LlmImageContent(string MediaType, string Base64Data);

/// <summary>
/// Un mensaje de la conversación. Un asistente puede traer texto, llamadas a
/// herramienta o ambas; un mensaje <see cref="LlmRole.Tool"/> trae el resultado
/// en <paramref name="Text"/> y el id de la llamada que responde.
/// </summary>
public sealed record LlmMessage(
    LlmRole Role,
    string? Text = null,
    IReadOnlyList<LlmToolCall>? ToolCalls = null,
    string? ToolCallId = null,
    IReadOnlyList<LlmImageContent>? Images = null)
{
    public static LlmMessage System(string text) => new(LlmRole.System, text);
    public static LlmMessage User(string text) => new(LlmRole.User, text);
    public static LlmMessage Assistant(string? text, IReadOnlyList<LlmToolCall>? toolCalls = null) =>
        new(LlmRole.Assistant, text, toolCalls);
    public static LlmMessage ToolResult(string toolCallId, string result) =>
        new(LlmRole.Tool, result, ToolCallId: toolCallId);
}

/// <summary>
/// Herramienta que el modelo puede pedir. El esquema de parámetros es JSON
/// Schema tal cual: es el mismo formato que expone el catálogo MCP, así que no
/// se traduce dos veces.
/// </summary>
public sealed record LlmToolDefinition(string Name, string Description, JsonElement ParametersSchema);

/// <summary>Llamada a herramienta pedida por el modelo; los argumentos van como JSON crudo.</summary>
public sealed record LlmToolCall(string Id, string Name, string ArgumentsJson);

/// <summary>
/// Petición de completado. <paramref name="Model"/> nulo usa el modelo por
/// defecto configurado del proveedor; <paramref name="MaxOutputTokens"/> nulo
/// usa el tope por defecto del adaptador y nunca supera la capacidad declarada
/// (se recorta a ella, documentado en cada adaptador).
/// </summary>
public sealed record LlmCompletionRequest(
    IReadOnlyList<LlmMessage> Messages,
    IReadOnlyList<LlmToolDefinition>? Tools = null,
    string? Model = null,
    int? MaxOutputTokens = null,
    double? Temperature = null);

public enum LlmStopReason
{
    EndTurn,
    ToolUse,
    MaxTokens,
    Other
}

/// <summary>Consumo reportado por el proveedor; es la base para medir el incluido por plan.</summary>
public sealed record LlmUsage(int InputTokens, int OutputTokens)
{
    public int TotalTokens => InputTokens + OutputTokens;
}

/// <summary>Respuesta del modelo: texto, llamadas a herramienta, motivo de parada y consumo.</summary>
public sealed record LlmCompletion(
    string ProviderKey,
    string Model,
    string? Text,
    IReadOnlyList<LlmToolCall> ToolCalls,
    LlmStopReason StopReason,
    LlmUsage Usage);

/// <summary>
/// Validación compartida por todos los adaptadores (incluido el falso) para que
/// sustituir un proveedor por otro no cambie los errores: la misma petición
/// inválida o fuera de capacidad se rechaza igual antes de salir a la red.
/// </summary>
internal static class LlmRequestGuard
{
    /// <summary>Tope de salida por defecto cuando la petición no pide uno (default reversible).</summary>
    public const int DefaultMaxOutputTokens = 4096;

    public static int EnsureSupported(ILlmProvider provider, LlmCompletionRequest request)
    {
        if (request.Messages.Count == 0)
            throw new LlmInvalidRequestException("La conversación no puede ir vacía.");
        if (request.Tools is { Count: > 0 } && !provider.Capabilities.SupportsTools)
            throw new LlmCapabilityNotSupportedException(provider.ProviderKey, "herramientas");
        if (request.Messages.Any(m => m.Images is { Count: > 0 }) && !provider.Capabilities.SupportsVision)
            throw new LlmCapabilityNotSupportedException(provider.ProviderKey, "visión");
        if (request.MaxOutputTokens is <= 0)
            throw new LlmInvalidRequestException("El tope de tokens de salida debe ser positivo.");
        if (request.Temperature is < 0 or > 2)
            throw new LlmInvalidRequestException("La temperatura debe estar entre 0 y 2.");

        var requested = request.MaxOutputTokens ?? DefaultMaxOutputTokens;
        return Math.Min(requested, provider.Capabilities.MaxOutputTokens);
    }
}

/// <summary>La configuración trae cadenas vacías donde el código espera ausencia: se normalizan aquí.</summary>
internal static class LlmConfigText
{
    public static string FirstNonEmpty(params string?[] values) =>
        values.First(v => !string.IsNullOrWhiteSpace(v))!.Trim();
}

/// <summary>
/// Resuelve el proveedor activo desde la configuración (<c>Ai:Provider</c>).
/// Falla cerrado: sin proveedor configurado o con una clave desconocida no hay
/// agente, nunca se sustituye en silencio por otro proveedor.
/// </summary>
public sealed class LlmProviderRegistry(IEnumerable<ILlmProvider> providers, IOptions<LlmOptions> options)
{
    private readonly IReadOnlyDictionary<string, ILlmProvider> _byKey = Index(providers);
    private readonly LlmOptions _options = options.Value;

    /// <summary>Claves registradas, para diagnóstico sin exponer configuración.</summary>
    public IReadOnlyCollection<string> RegisteredKeys => _byKey.Keys.ToArray();

    public ILlmProvider Resolve()
    {
        if (string.IsNullOrWhiteSpace(_options.Provider))
            throw new LlmNotConfiguredException(
                "El agente de IA no está configurado: falta Ai__Provider (openai o anthropic) en el entorno del servidor.");
        return For(_options.Provider);
    }

    public ILlmProvider For(string providerKey) =>
        _byKey.TryGetValue(providerKey.Trim(), out var provider)
            ? provider
            : throw new LlmNotConfiguredException(
                $"No hay proveedor de IA '{providerKey}' registrado. Registrados: {string.Join(", ", _byKey.Keys.Order())}.");

    private static IReadOnlyDictionary<string, ILlmProvider> Index(IEnumerable<ILlmProvider> providers)
    {
        var byKey = new Dictionary<string, ILlmProvider>(StringComparer.OrdinalIgnoreCase);
        foreach (var provider in providers)
        {
            if (!byKey.TryAdd(provider.ProviderKey, provider))
                throw new InvalidOperationException(
                    $"Hay dos proveedores de IA registrados con la clave '{provider.ProviderKey}'.");
        }
        return byKey;
    }
}

/// <summary>Base de los errores del puerto: el agente los distingue por tipo, no parseando texto.</summary>
public abstract class LlmException(string message) : Exception(message);

/// <summary>Sin proveedor o sin clave configurada. Falla cerrado antes de cualquier llamada.</summary>
public sealed class LlmNotConfiguredException(string message) : LlmException(message);

/// <summary>La petición es inválida en sí misma (vacía, tope o temperatura fuera de rango).</summary>
public sealed class LlmInvalidRequestException(string message) : LlmException(message);

/// <summary>El proveedor no declara la capacidad que la petición necesita.</summary>
public sealed class LlmCapabilityNotSupportedException(string providerKey, string capability)
    : LlmException($"El proveedor de IA '{providerKey}' no soporta {capability}.")
{
    public string ProviderKey { get; } = providerKey;
    public string Capability { get; } = capability;
}

/// <summary>El proveedor rechazó la credencial (401/403). El mensaje nunca trae la clave.</summary>
public sealed class LlmAuthenticationException(string providerKey)
    : LlmException($"El proveedor de IA '{providerKey}' rechazó la credencial configurada.")
{
    public string ProviderKey { get; } = providerKey;
}

/// <summary>El proveedor pidió esperar (429); quien llama decide si reintenta y cuándo.</summary>
public sealed class LlmRateLimitException(string providerKey, TimeSpan? retryAfter)
    : LlmException($"El proveedor de IA '{providerKey}' limitó la velocidad de peticiones.")
{
    public string ProviderKey { get; } = providerKey;
    public TimeSpan? RetryAfter { get; } = retryAfter;
}

/// <summary>El proveedor rechazó la petición por su contenido (4xx distinto de 401/403/429).</summary>
public sealed class LlmRequestRejectedException(string providerKey, int statusCode, string? providerErrorType)
    : LlmException($"El proveedor de IA '{providerKey}' rechazó la petición (HTTP {statusCode}" +
        (providerErrorType is null ? ")." : $", tipo {providerErrorType})."))
{
    public string ProviderKey { get; } = providerKey;
    public int StatusCode { get; } = statusCode;
    public string? ProviderErrorType { get; } = providerErrorType;
}

/// <summary>Red caída, timeout o 5xx del proveedor: no se sabe si procesó la petición.</summary>
public sealed class LlmProviderUnavailableException(string providerKey, string detail)
    : LlmException($"El proveedor de IA '{providerKey}' no está disponible: {detail}")
{
    public string ProviderKey { get; } = providerKey;
}

/// <summary>El proveedor respondió algo que no se pudo interpretar como completado.</summary>
public sealed class LlmInvalidResponseException(string providerKey)
    : LlmException($"El proveedor de IA '{providerKey}' devolvió una respuesta que no se pudo leer.")
{
    public string ProviderKey { get; } = providerKey;
}
