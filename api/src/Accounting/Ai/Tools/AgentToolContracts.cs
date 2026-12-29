using System.Text.Json;

namespace Accounting.Ai.Tools;

/// <summary>
/// Nivel de riesgo declarado por cada herramienta del agente. La lectura se
/// ejecuta directo; la escritura nace como <see cref="WriteWithApproval"/>:
/// el agente propone una tarjeta persistida y la persona la aprueba, edita o
/// rechaza antes de que exista cualquier registro. <see cref="WriteDirect"/>
/// queda declarado para que el catálogo pueda describirlo, pero el registro
/// lo rechaza al arrancar: ninguna herramienta escribe directo.
/// </summary>
public enum AgentToolRisk
{
    Read,
    WriteWithApproval,
    WriteDirect
}

/// <summary>
/// Permiso que exige una herramienta, separado del rol concreto de la
/// membresía: los de lectura los tienen Admin, Accountant y Viewer (las
/// mismas pantallas que ya leen); los de escritura espejan la pantalla que
/// crea lo mismo (borrador y recordatorio Admin/Accountant, tercero solo
/// Admin) y Viewer nunca escribe. El mapeo permiso → roles vive en
/// <see cref="AgentToolPermissions"/>, en un solo sitio.
/// </summary>
public enum AgentToolPermission
{
    AccountingRead,
    MastersRead,
    DashboardRead,
    AccountingWrite,
    MastersWrite,
    RemindersWrite
}

/// <summary>Qué roles de la empresa cumplen cada permiso de herramienta. Deniega por defecto.</summary>
public static class AgentToolPermissions
{
    private static readonly string[] ReadRoles = ["Admin", "Accountant", "Viewer"];
    private static readonly string[] WriteRoles = ["Admin", "Accountant"];
    private static readonly string[] AdminOnlyRoles = ["Admin"];

    public static IReadOnlyList<string> AllowedRoles(AgentToolPermission permission) => permission switch
    {
        AgentToolPermission.AccountingRead => ReadRoles,
        AgentToolPermission.MastersRead => ReadRoles,
        AgentToolPermission.DashboardRead => ReadRoles,
        AgentToolPermission.AccountingWrite => WriteRoles,
        AgentToolPermission.MastersWrite => AdminOnlyRoles,
        AgentToolPermission.RemindersWrite => WriteRoles,
        _ => []
    };

    public static bool IsAllowed(AgentToolPermission permission, string? role) =>
        role is not null && AllowedRoles(permission).Contains(role);
}

/// <summary>
/// Ficha de una herramienta en el catálogo MCP interno: nombre estable,
/// descripción para el modelo, esquema JSON de parámetros (el mismo formato
/// que consume el puerto LLM de la pieza 1), permiso exigido y riesgo.
/// </summary>
public sealed record AgentToolDefinition(
    string Name,
    string Description,
    JsonElement ParametersSchema,
    AgentToolPermission Permission,
    AgentToolRisk Risk)
{
    /// <summary>La misma ficha en el formato que se le ofrece al modelo; no se traduce dos veces.</summary>
    public LlmToolDefinition ToLlmToolDefinition() => new(Name, Description, ParametersSchema);

    /// <summary>Esquema JSON literal, clonado para que viva más que el documento que lo parseó.</summary>
    public static JsonElement Schema(string json) => JsonDocument.Parse(json).RootElement.Clone();
}

/// <summary>
/// Empresa y usuario en cuyo nombre corre una llamada. No trae el rol: el rol
/// sale siempre del contexto de empresa ya resuelto contra la membresía
/// (<c>ICurrentCompanyContext</c>), nunca de quien pide la llamada, para que
/// el agente no pueda declararse un rol que el usuario no tiene. El ejecutor
/// exige que empresa y usuario coincidan con ese contexto resuelto.
/// </summary>
public sealed record AgentToolContext(
    long CompanyId, long UserId, long? ConversationId = null, long? SourceMessageId = null);

/// <summary>Pantalla fuente de una respuesta, para enlazarla desde el chat («ver en la balanza»).</summary>
public sealed record AgentToolSourceScreen(string Label, string Route);

/// <summary>
/// Resultado interno de una herramienta: datos ya serializados en JSON
/// (camelCase, campos en español), pantalla fuente, filas devueltas y si la
/// respuesta viene recortada por los límites.
/// </summary>
public sealed record AgentToolOutcome(
    JsonElement Data,
    AgentToolSourceScreen Source,
    int? RowCount = null,
    bool Truncated = false,
    Proposals.AgentWriteProposalCardDto? Proposal = null);

/// <summary>
/// Herramienta de solo lectura. Interfaz chica y segregada de la de
/// escritura: quien implementa lectura no finge poder escribir. Llama a los
/// servicios existentes (nunca a controladores HTTP ni a repositorios), así
/// que hereda sus validaciones y su aislamiento por empresa.
/// </summary>
public interface IReadAgentTool
{
    AgentToolDefinition Definition { get; }

    Task<AgentToolOutcome> ExecuteAsync(
        AgentToolContext context, JsonElement arguments, CancellationToken cancellationToken);
}

/// <summary>
/// Herramienta de escritura con aprobación, segregada de la de lectura: su
/// único método PROPONE. Crea la tarjeta pendiente persistida y la devuelve
/// para que la persona la apruebe, edite o rechace; no existe método que
/// ejecute la escritura, así que ni el modelo ni un error del loop pueden
/// crear el registro sin aprobación humana. La ejecución al aprobar vive en
/// el servicio de propuestas, fuera del alcance del modelo.
/// </summary>
public interface IWriteAgentTool
{
    AgentToolDefinition Definition { get; }

    Task<AgentToolOutcome> ProposeAsync(
        AgentToolContext context, JsonElement arguments, CancellationToken cancellationToken);
}

/// <summary>
/// Lo que recibe quien invocó la herramienta (el loop del agente): éxito con
/// datos y pantalla fuente, o error con código estable y mensaje accionable
/// en español. Nunca trae datos de otra empresa ni detalle interno.
/// </summary>
public sealed record AgentToolResult(
    bool IsSuccess,
    string ToolName,
    JsonElement? Data,
    AgentToolSourceScreen? Source,
    int? RowCount,
    bool Truncated,
    string? ErrorCode,
    string? ErrorMessage,
    Proposals.AgentWriteProposalCardDto? Proposal = null)
{
    public static AgentToolResult Ok(string toolName, AgentToolOutcome outcome) =>
        new(true, toolName, outcome.Data, outcome.Source, outcome.RowCount, outcome.Truncated,
            null, null, outcome.Proposal);

    public static AgentToolResult Fail(string toolName, string errorCode, string errorMessage) =>
        new(false, toolName, null, null, null, false, errorCode, errorMessage);
}

/// <summary>
/// Error esperado de una herramienta (argumentos inválidos, registro no
/// encontrado en la empresa activa): código estable para decidir y mensaje
/// en español para mostrar. No es un 500 ni filtra existencia ajena: lo de
/// otra empresa se reporta igual que lo que no existe.
/// </summary>
public sealed class AgentToolException(string errorCode, string message) : Exception(message)
{
    public string ErrorCode { get; } = errorCode;

    public static AgentToolException InvalidArguments(string message) =>
        new(AgentToolErrorCodes.InvalidArguments, message);

    public static AgentToolException NotFound(string message) =>
        new(AgentToolErrorCodes.NotFound, message);
}

/// <summary>Códigos estables de error de herramientas; el texto libre no se parsea para decidir.</summary>
public static class AgentToolErrorCodes
{
    public const string InvalidArguments = "argumentos_invalidos";
    public const string NotFound = "no_encontrado";
    public const string PermissionDenied = "permiso_denegado";
    public const string UnknownTool = "herramienta_no_disponible";
    public const string ResponseTooLarge = "respuesta_demasiado_grande";
    public const string InternalError = "error_interno";
}

/// <summary>Topes de las herramientas de lectura: filas, texto y tamaño, en un solo sitio.</summary>
public static class AgentToolLimits
{
    /// <summary>Filas por defecto cuando la llamada no pide límite.</summary>
    public const int DefaultRows = 25;

    /// <summary>Techo duro de filas por llamada, pida lo que pida el modelo.</summary>
    public const int MaxRows = 100;

    /// <summary>Largo máximo de un texto de búsqueda.</summary>
    public const int MaxTextLength = 100;

    /// <summary>Líneas máximas del detalle de un comprobante; el resto se marca recortado.</summary>
    public const int MaxDetailLines = 200;

    /// <summary>Caracteres máximos de los argumentos JSON de una llamada.</summary>
    public const int MaxArgumentsChars = 8192;

    /// <summary>Caracteres máximos de la respuesta serializada; más que esto se pide acotar filtros.</summary>
    public const int MaxResponseChars = 65536;
}

/// <summary>Cómo terminó una llamada a herramienta, para la auditoría.</summary>
public enum AgentToolCallOutcome
{
    Succeeded,
    Denied,
    InvalidArguments,
    NotFound,
    UnknownTool,
    Proposed,
    ResponseTooLarge,
    Failed
}

/// <summary>
/// Auditoría de una llamada: quién, en qué empresa, qué herramienta, qué
/// parámetros traía (solo los nombres, nunca los valores: un texto de
/// búsqueda o un id no se guardan), cuántas filas devolvió y cómo terminó.
/// Sin datos sensibles por diseño.
/// </summary>
public sealed record AgentToolCallAudit(
    long CompanyId,
    long UserId,
    string ToolName,
    AgentToolCallOutcome Outcome,
    IReadOnlyList<string> ArgumentNames,
    int? RowCount,
    long DurationMs,
    DateTimeOffset OccurredAt);

/// <summary>Puerto de auditoría de llamadas; la implementación de hoy escribe log estructurado.</summary>
public interface IAgentToolCallAuditWriter
{
    void Record(AgentToolCallAudit audit);
}

/// <summary>Serialización única de los datos que devuelve una herramienta: camelCase, como el resto del API.</summary>
public static class AgentToolJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static JsonElement Serialize<T>(T value) =>
        JsonSerializer.SerializeToElement(value, Options);
}
