using System.Text.Json;
using System.Text.RegularExpressions;
using Accounting.Ai.Proposals;

namespace Accounting.Ai.Chat;

/// <summary>
/// Límites del chat del agente (sección <c>Ai:Chat</c>, se cambian por entorno
/// sin recompilar: Ai__Chat__MonthlyTokenLimit, etc.). Todos son defaults
/// reversibles pendientes de decisión de planes: incluido mensual por empresa
/// y tope por conversación. Falla cerrado: un límite en 0 o negativo no es
/// «ilimitado», es sin cupo y el agente deniega antes de llamar al proveedor.
/// </summary>
public sealed class AgentChatOptions
{
    public const string SectionName = "Ai:Chat";

    /// <summary>Tokens (entrada+salida) incluidos por empresa y mes calendario (hora de Bogotá).</summary>
    public long MonthlyTokenLimit { get; set; } = 1_000_000;

    /// <summary>Tokens máximos que puede consumir una sola conversación en su vida.</summary>
    public long ConversationTokenLimit { get; set; } = 100_000;

    /// <summary>Llamadas al proveedor por turno (cada vuelta del loop cuenta una).</summary>
    public int MaxIterationsPerTurn { get; set; } = 6;

    /// <summary>Herramientas que el modelo puede pedir en un turno, sumando todas las vueltas.</summary>
    public int MaxToolCallsPerTurn { get; set; } = 12;

    /// <summary>Caracteres máximos del mensaje del usuario.</summary>
    public int MaxMessageChars { get; set; } = 4_000;

    /// <summary>Mensajes de historial (usuario/asistente) que se reenvían al modelo.</summary>
    public int MaxHistoryMessages { get; set; } = 40;

    /// <summary>Tope de tokens de salida por llamada al proveedor.</summary>
    public int MaxOutputTokensPerCall { get; set; } = 2_048;

    /// <summary>Temperatura: baja, es contabilidad, no literatura.</summary>
    public double Temperature { get; set; } = 0.2;
}

/// <summary>
/// Contexto de la pantalla desde la que pregunta el usuario («este
/// comprobante», «este periodo»). Lo envía el cliente y por eso es DATO, nunca
/// instrucción: se valida con lista blanca (ruta interna conocida, textos
/// acotados, ids públicos GUID) y se le presenta al modelo en un bloque
/// marcado como dato. Un contexto inválido se rechaza, no se recorta en
/// silencio ni se le pasa crudo al modelo.
/// </summary>
public sealed record AgentScreenContext(
    string Route,
    string? Label = null,
    string? EntityType = null,
    Guid? EntityPublicId = null,
    Guid? PeriodPublicId = null)
{
    private static readonly string[] AllowedRoutePrefixes =
    [
        "/panel", "/balanza", "/libro-mayor", "/polizas", "/cuentas", "/maestros",
        "/periodos", "/facturacion", "/suscripcion", "/recordatorios", "/reportes"
    ];

    private static readonly Regex RoutePattern = new(
        @"^/[a-z0-9][a-z0-9\-/]*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex EntityTypePattern = new(
        @"^[a-z][a-z0-9_]{0,39}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Valida y normaliza; cualquier cosa fuera de la lista blanca es error en español.</summary>
    public AgentScreenContext Validate()
    {
        var route = Route?.Trim() ?? string.Empty;
        if (route.Length is 0 or > 200 || !RoutePattern.IsMatch(route)
            || !AllowedRoutePrefixes.Any(p => route == p || route.StartsWith(p + "/", StringComparison.Ordinal)))
            throw new AgentChatValidationException(
                "El contexto de pantalla trae una ruta no válida. Recarga la página e intenta de nuevo.");

        var label = string.IsNullOrWhiteSpace(Label) ? null : Label.Trim();
        if (label is { Length: > 120 })
            throw new AgentChatValidationException("El contexto de pantalla trae una etiqueta demasiado larga.");

        var entityType = string.IsNullOrWhiteSpace(EntityType) ? null : EntityType.Trim();
        if (entityType is not null && !EntityTypePattern.IsMatch(entityType))
            throw new AgentChatValidationException("El contexto de pantalla trae un tipo de registro no válido.");

        if (EntityPublicId is { } entityId && entityId == Guid.Empty)
            throw new AgentChatValidationException("El contexto de pantalla trae un registro no válido.");
        if (PeriodPublicId is { } periodId && periodId == Guid.Empty)
            throw new AgentChatValidationException("El contexto de pantalla trae un periodo no válido.");

        return new AgentScreenContext(route, label, entityType, EntityPublicId, PeriodPublicId);
    }

    /// <summary>JSON acotado que se persiste y se le muestra al modelo como dato.</summary>
    public string ToJson() => JsonSerializer.Serialize(new
    {
        ruta = Route,
        etiqueta = Label,
        tipoRegistro = EntityType,
        registroId = EntityPublicId,
        periodoId = PeriodPublicId
    }, AgentChatJson.Options);
}

/// <summary>Serialización única del chat: camelCase, como el resto del API.</summary>
public static class AgentChatJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        // Español legible para el modelo y en BD, sin escapes \u00F3.
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
}

/// <summary>Lo que manda el cliente para un turno del chat.</summary>
public sealed record AgentChatSendInput(
    string Message,
    AgentScreenContext? ScreenContext = null,
    string? IdempotencyKey = null);

public sealed record AgentConversationDto(
    Guid PublicId, string? Title, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed record AgentMessageDto(
    Guid PublicId, string Role, string? Content,
    IReadOnlyList<AgentSourceScreenDto> SourceScreens, DateTimeOffset CreatedAt);

public sealed record AgentSourceScreenDto(string Label, string Route);

/// <summary>Cómo terminó el turno; el front lo usa para avisar sin parsear texto.</summary>
public static class AgentTurnOutcome
{
    public const string Completed = "completado";
    public const string IterationLimit = "tope_iteraciones";
    public const string UsageLimit = "limite_consumo";
}

/// <summary>
/// Respuesta de un turno: texto, pantallas fuente, tarjetas de aprobación
/// que el modelo propuso en el turno (pendientes, nada creado todavía),
/// consumo del turno y motivo de cierre.
/// </summary>
public sealed record AgentChatTurnDto(
    Guid ConversationPublicId,
    Guid UserMessagePublicId,
    Guid AssistantMessagePublicId,
    string Reply,
    IReadOnlyList<AgentSourceScreenDto> SourceScreens,
    IReadOnlyList<AgentWriteProposalCardDto> Proposals,
    string Outcome,
    int Iterations,
    int ToolCalls,
    int InputTokens,
    int OutputTokens);

/// <summary>Estado del agente para la empresa activa: disponible o motivo claro, y consumo del mes.</summary>
public sealed record AgentChatStatusDto(
    bool Available,
    string? UnavailableReason,
    string? ProviderKey,
    long MonthlyTokensUsed,
    long MonthlyTokenLimit,
    long MonthlyCalls);

/// <summary>Consumo acumulado que devuelve el repositorio para aplicar límites.</summary>
public sealed record AgentUsageTotals(long Tokens, long Calls, long ToolCalls);

/// <summary>
/// Auditoría de un turno completo (las herramientas ya auditan cada llamada
/// por su puerto): quién, en qué empresa y conversación, proveedor/modelo,
/// iteraciones, herramientas pedidas por nombre, tokens y cómo terminó.
/// Nunca trae el texto del usuario ni la respuesta.
/// </summary>
public sealed record AgentChatTurnAudit(
    long CompanyId,
    long UserId,
    Guid ConversationPublicId,
    string ProviderKey,
    string? Model,
    string Outcome,
    int Iterations,
    IReadOnlyList<string> ToolNames,
    int InputTokens,
    int OutputTokens,
    long DurationMs,
    DateTimeOffset OccurredAt);

public interface IAgentChatAuditWriter
{
    void Record(AgentChatTurnAudit audit);
}

/// <summary>La conversación no existe para esta empresa+usuario (o es de otra: no se confirma).</summary>
public sealed class AgentConversationNotFoundException()
    : Exception("La conversación no existe en la empresa activa.");

/// <summary>El agente no está disponible: sin proveedor, país no soportado o proveedor sin herramientas.</summary>
public sealed class AgentNotAvailableException(string message) : Exception(message);

/// <summary>Se alcanzó el límite de consumo mensual o de la conversación. Falla cerrado, sin llamar.</summary>
public sealed class AgentUsageLimitException(string message) : Exception(message);

/// <summary>Datos del turno no válidos (mensaje, contexto de pantalla, clave de idempotencia).</summary>
public sealed class AgentChatValidationException(string message) : Exception(message);

/// <summary>La clave de idempotencia ya se usó con otro mensaje u otra conversación.</summary>
public sealed class AgentIdempotencyConflictException()
    : Exception("Esa clave de idempotencia ya se usó con un mensaje distinto." );

/// <summary>
/// El proveedor falló durante el turno. Trae el código estable y si es un
/// límite de velocidad suyo (429) o indisponibilidad (502/503), para mapear a
/// HTTP sin parsear texto y sin filtrar detalle del proveedor.
/// </summary>
public sealed class AgentProviderException(string message, string code, TimeSpan? retryAfter = null)
    : Exception(message)
{
    public string Code { get; } = code;
    public TimeSpan? RetryAfter { get; } = retryAfter;
}

public static class AgentProviderErrorCodes
{
    public const string RateLimited = "proveedor_limitado";
    public const string Unavailable = "proveedor_no_disponible";
    public const string Rejected = "proveedor_rechazo";
}
