namespace Accounting.Domain.Ai;

public enum AgentMessageRole { User, Assistant, Tool }

/// <summary>
/// Estado de una fila de consumo. La llamada al proveedor se reserva antes de
/// salir a la red (con tokens estimados) y se confirma con el consumo real al
/// volver; si el proveedor falla, la reserva se reversa y queda auditada. Una
/// reserva vieja sin confirmar (proceso caído) deja de contar tras la ventana
/// de vigencia que aplica el repositorio al sumar.
/// </summary>
public enum AgentUsageStatus { Reserved, Confirmed, Reversed }

/// <summary>
/// Conversación del agente de IA: pertenece a una empresa y a un usuario, y
/// solo ese usuario la ve (ni Admin ve conversaciones ajenas: traen preguntas
/// y cifras de quien preguntó). El título sale del primer mensaje.
/// </summary>
public sealed class AgentConversation
{
    public long Id { get; private set; }
    public Guid PublicId { get; private set; }
    public long CompanyId { get; private set; }
    public long UserId { get; private set; }
    public string? Title { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private AgentConversation() { }

    public static AgentConversation Create(long companyId, long userId, string? title, DateTimeOffset now) => new()
    {
        CompanyId = companyId,
        UserId = userId,
        Title = TrimTitle(title),
        CreatedAt = now,
        UpdatedAt = now
    };

    public void Touch(DateTimeOffset now) => UpdatedAt = now;

    public bool BelongsTo(long companyId, long userId) => CompanyId == companyId && UserId == userId;

    private static string? TrimTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return null;
        var trimmed = title.Trim();
        return trimmed.Length <= 120 ? trimmed : trimmed[..120];
    }
}

/// <summary>
/// Mensaje persistido de la conversación. Usuario y asistente traen texto; el
/// asistente puede traer además las llamadas a herramienta que pidió (JSON) y
/// las pantallas fuente que citó (JSON). El mensaje de herramienta guarda el
/// resultado que se le devolvió al modelo, para auditar qué vio. El contexto
/// de pantalla que envió el cliente va en <see cref="ScreenContextJson"/>:
/// es dato, nunca instrucción, y así se le presenta al modelo al rearmar el
/// historial.
///
/// Idempotencia: el mensaje de usuario puede traer clave del cliente; la
/// respuesta final del asistente apunta a ese mensaje
/// (<see cref="ReplyToMessageId"/>), así reenviar la misma clave devuelve la
/// misma respuesta sin volver a llamar al proveedor ni cobrar consumo.
/// </summary>
public sealed class AgentMessage
{
    public long Id { get; private set; }
    public Guid PublicId { get; private set; }
    public long CompanyId { get; private set; }
    public long UserId { get; private set; }
    public long ConversationId { get; private set; }
    public AgentMessageRole Role { get; private set; }
    public string? Content { get; private set; }
    public string? ToolCallsJson { get; private set; }
    public string? ToolName { get; private set; }
    public string? ToolCallId { get; private set; }
    public string? SourceScreensJson { get; private set; }
    public string? ScreenContextJson { get; private set; }
    public string? IdempotencyKey { get; private set; }
    public long? ReplyToMessageId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private AgentMessage() { }

    public static AgentMessage User(long companyId, long userId, long conversationId, string content,
        string? screenContextJson, string? idempotencyKey, DateTimeOffset now) => new()
        {
            CompanyId = companyId,
            UserId = userId,
            ConversationId = conversationId,
            Role = AgentMessageRole.User,
            Content = content,
            ScreenContextJson = screenContextJson,
            IdempotencyKey = idempotencyKey,
            CreatedAt = now
        };

    public static AgentMessage Assistant(long companyId, long userId, long conversationId, string? content,
        string? toolCallsJson, string? sourceScreensJson, long? replyToMessageId, DateTimeOffset now) => new()
        {
            CompanyId = companyId,
            UserId = userId,
            ConversationId = conversationId,
            Role = AgentMessageRole.Assistant,
            Content = content,
            ToolCallsJson = toolCallsJson,
            SourceScreensJson = sourceScreensJson,
            ReplyToMessageId = replyToMessageId,
            CreatedAt = now
        };

    public static AgentMessage Tool(long companyId, long userId, long conversationId, string toolName,
        string toolCallId, string resultJson, DateTimeOffset now) => new()
        {
            CompanyId = companyId,
            UserId = userId,
            ConversationId = conversationId,
            Role = AgentMessageRole.Tool,
            Content = resultJson,
            ToolName = toolName,
            ToolCallId = toolCallId,
            CreatedAt = now
        };
}

/// <summary>
/// Consumo de una llamada al proveedor, medido por empresa (y conversación):
/// tokens de entrada/salida reales al confirmar, tokens reservados estimados
/// mientras la llamada está en curso y cuántas herramientas pidió el modelo.
/// Es la base del límite mensual/conversación y de la auditoría de consumo;
/// no guarda prompt ni respuesta.
/// </summary>
public sealed class AgentUsageEntry
{
    public long Id { get; private set; }
    public long CompanyId { get; private set; }
    public long UserId { get; private set; }
    public long ConversationId { get; private set; }
    public string ProviderKey { get; private set; } = string.Empty;
    public string? Model { get; private set; }
    public AgentUsageStatus Status { get; private set; }
    public int ReservedTokens { get; private set; }
    public int InputTokens { get; private set; }
    public int OutputTokens { get; private set; }
    public int ToolCallCount { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? SettledAt { get; private set; }

    /// <summary>Tokens que cuentan contra el límite según el estado de la fila.</summary>
    public int CountedTokens => Status switch
    {
        AgentUsageStatus.Confirmed => InputTokens + OutputTokens,
        AgentUsageStatus.Reserved => ReservedTokens,
        _ => 0
    };

    private AgentUsageEntry() { }

    public static AgentUsageEntry Reserve(long companyId, long userId, long conversationId,
        string providerKey, int reservedTokens, DateTimeOffset now)
    {
        if (reservedTokens <= 0)
            throw new ArgumentException("La reserva de consumo debe ser positiva.", nameof(reservedTokens));
        return new AgentUsageEntry
        {
            CompanyId = companyId,
            UserId = userId,
            ConversationId = conversationId,
            ProviderKey = providerKey,
            Status = AgentUsageStatus.Reserved,
            ReservedTokens = reservedTokens,
            CreatedAt = now
        };
    }

    public void Confirm(string model, int inputTokens, int outputTokens, int toolCallCount, DateTimeOffset now)
    {
        if (Status != AgentUsageStatus.Reserved)
            throw new InvalidOperationException("Solo una reserva vigente se puede confirmar.");
        Model = model;
        InputTokens = Math.Max(0, inputTokens);
        OutputTokens = Math.Max(0, outputTokens);
        ToolCallCount = Math.Max(0, toolCallCount);
        Status = AgentUsageStatus.Confirmed;
        SettledAt = now;
    }

    public void Reverse(DateTimeOffset now)
    {
        if (Status != AgentUsageStatus.Reserved) return;
        Status = AgentUsageStatus.Reversed;
        SettledAt = now;
    }
}
