namespace Accounting.Domain.Ai;

/// <summary>
/// Escrituras que el agente puede proponer. Es una lista cerrada a propósito:
/// contabilizar, reversar, cerrar, roles, datos fiscales, pago y borrar no
/// existen como tipo de propuesta, así que ni el modelo ni un cliente de la
/// API pueden pedirlos por esta vía.
/// </summary>
public enum AgentWriteProposalKind
{
    JournalEntryDraft,
    Party,
    Reminder
}

/// <summary>
/// Estado de una propuesta de escritura del agente. Nace
/// <see cref="Pending"/> y no crea nada; solo la aprobación humana la pasa a
/// <see cref="Executing"/> (reclamo atómico contra doble aprobación) y de ahí
/// a <see cref="Approved"/> con el resultado, o de vuelta a
/// <see cref="Pending"/> si la validación del servicio rechaza la creación
/// (la persona puede editar y reintentar). <see cref="Rejected"/> y
/// <see cref="Expired"/> son finales.
/// </summary>
public enum AgentWriteProposalStatus
{
    Pending,
    Executing,
    Approved,
    Rejected,
    Expired
}

/// <summary>
/// Tarjeta de aprobación persistida: lo que el modelo propuso (payload JSON
/// ya normalizado y resumen legible), de quién es (empresa+usuario, igual que
/// la conversación), cuándo vence y cómo se resolvió. La auditoría completa
/// vive aquí: quién propuso (<see cref="UserId"/>), quién aprobó o rechazó
/// (<see cref="ResolvedByUserId"/>), cuándo y qué se creó
/// (<see cref="ResultPublicId"/>). El payload es el contenido editable de la
/// tarjeta; al aprobar se ejecuta tal cual quedó, nunca el texto del modelo.
/// </summary>
public sealed class AgentWriteProposal
{
    public long Id { get; private set; }
    public Guid PublicId { get; private set; }
    public long CompanyId { get; private set; }
    public long UserId { get; private set; }
    public long? ConversationId { get; private set; }
    public long? SourceMessageId { get; private set; }
    public AgentWriteProposalKind Kind { get; private set; }
    public string ToolName { get; private set; } = string.Empty;
    public string PayloadJson { get; private set; } = string.Empty;
    public string Summary { get; private set; } = string.Empty;
    public AgentWriteProposalStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? EditedAt { get; private set; }
    public DateTimeOffset? ClaimedAt { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }
    public long? ResolvedByUserId { get; private set; }
    public Guid? ResultPublicId { get; private set; }
    public string? LastError { get; private set; }

    private AgentWriteProposal() { }

    public static AgentWriteProposal Create(
        long companyId, long userId, long? conversationId, long? sourceMessageId,
        AgentWriteProposalKind kind, string toolName, string payloadJson, string summary,
        DateTimeOffset now, DateTimeOffset expiresAt) => new()
        {
            CompanyId = companyId,
            UserId = userId,
            ConversationId = conversationId,
            SourceMessageId = sourceMessageId,
            Kind = kind,
            ToolName = toolName,
            PayloadJson = payloadJson,
            Summary = summary,
            Status = AgentWriteProposalStatus.Pending,
            CreatedAt = now,
            ExpiresAt = expiresAt
        };

    public bool BelongsTo(long companyId, long userId) => CompanyId == companyId && UserId == userId;

    public bool IsExpiredAt(DateTimeOffset now) =>
        Status == AgentWriteProposalStatus.Pending && now >= ExpiresAt;

    /// <summary>Edición humana de la tarjeta: reemplaza el contenido, no extiende el vencimiento.</summary>
    public void Edit(string payloadJson, string summary, DateTimeOffset now)
    {
        EnsurePending("editar");
        PayloadJson = payloadJson;
        Summary = summary;
        EditedAt = now;
        LastError = null;
    }

    /// <summary>Marca el reclamo de ejecución en la instancia; el reclamo atómico lo hace el repositorio.</summary>
    public void MarkExecuting(DateTimeOffset now)
    {
        Status = AgentWriteProposalStatus.Executing;
        ClaimedAt = now;
    }

    /// <summary>La creación salió bien: queda quién aprobó y qué registro nació.</summary>
    public void MarkApproved(long approvedByUserId, Guid resultPublicId, DateTimeOffset now)
    {
        Status = AgentWriteProposalStatus.Approved;
        ResolvedByUserId = approvedByUserId;
        ResolvedAt = now;
        ResultPublicId = resultPublicId;
        LastError = null;
    }

    /// <summary>
    /// La validación del servicio rechazó la creación: vuelve a pendiente con
    /// el motivo visible en la tarjeta para editar y reintentar. Nada se creó.
    /// </summary>
    public void MarkExecutionFailed(string error)
    {
        Status = AgentWriteProposalStatus.Pending;
        ClaimedAt = null;
        LastError = error.Length <= 500 ? error : error[..500];
    }

    public void Reject(long rejectedByUserId, DateTimeOffset now)
    {
        EnsurePending("rechazar");
        Status = AgentWriteProposalStatus.Rejected;
        ResolvedByUserId = rejectedByUserId;
        ResolvedAt = now;
    }

    public void Expire(DateTimeOffset now)
    {
        if (Status != AgentWriteProposalStatus.Pending) return;
        Status = AgentWriteProposalStatus.Expired;
        ResolvedAt = now;
    }

    private void EnsurePending(string action)
    {
        if (Status != AgentWriteProposalStatus.Pending)
            throw new InvalidOperationException(
                $"Solo una propuesta pendiente se puede {action}; esta está en estado {Status}.");
    }
}
