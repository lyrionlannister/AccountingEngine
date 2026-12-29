using System.Text.Json;
using Accounting.Domain.Ai;

namespace Accounting.Ai.Proposals;

/// <summary>
/// Límites de las propuestas de escritura (sección <c>Ai:Proposals</c>, se
/// cambian por entorno: Ai__Proposals__ExpiryHours). Defaults reversibles:
/// la tarjeta vence a las 72 horas y un reclamo de ejecución abandonado
/// (proceso caído a mitad) se puede reclamar de nuevo a los 10 minutos.
/// Falla cerrado: valores no positivos no son «sin vencimiento», la propuesta
/// se rechaza antes de persistir.
/// </summary>
public sealed class AgentWriteProposalOptions
{
    public const string SectionName = "Ai:Proposals";

    /// <summary>Horas que la tarjeta pendiente sigue siendo aprobable.</summary>
    public int ExpiryHours { get; set; } = 72;

    /// <summary>Minutos tras los que un reclamo de ejecución se considera abandonado.</summary>
    public int ClaimStaleMinutes { get; set; } = 10;
}

/// <summary>
/// Tarjeta de aprobación tal como la ve el front (y como vuelve en la
/// respuesta del chat): qué se va a crear, el payload editable exacto, estado
/// en español, vencimiento y, si ya se aprobó, el registro creado y su ruta.
/// Nada de esto existe todavía mientras el estado sea «pendiente».
/// </summary>
public sealed record AgentWriteProposalCardDto(
    Guid PublicId,
    string Kind,
    string ToolName,
    string Status,
    string Title,
    string Summary,
    JsonElement Payload,
    Guid? ConversationPublicId,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? ResolvedAt,
    Guid? ResultPublicId,
    string? ResultRoute,
    string? Error);

/// <summary>Cómo se nombra cada tipo y estado hacia afuera, en un solo sitio.</summary>
public static class AgentWriteProposalNames
{
    public const string JournalEntryDraftKind = "comprobante_borrador";
    public const string PartyKind = "tercero";
    public const string ReminderKind = "recordatorio";

    public static string KindName(AgentWriteProposalKind kind) => kind switch
    {
        AgentWriteProposalKind.JournalEntryDraft => JournalEntryDraftKind,
        AgentWriteProposalKind.Party => PartyKind,
        AgentWriteProposalKind.Reminder => ReminderKind,
        _ => "desconocido"
    };

    public static string StatusName(AgentWriteProposalStatus status) => status switch
    {
        AgentWriteProposalStatus.Pending => "pendiente",
        AgentWriteProposalStatus.Executing => "ejecutando",
        AgentWriteProposalStatus.Approved => "aprobada",
        AgentWriteProposalStatus.Rejected => "rechazada",
        AgentWriteProposalStatus.Expired => "vencida",
        _ => "desconocido"
    };

    public static string Title(AgentWriteProposalKind kind) => kind switch
    {
        AgentWriteProposalKind.JournalEntryDraft => "Crear borrador de comprobante",
        AgentWriteProposalKind.Party => "Crear tercero",
        AgentWriteProposalKind.Reminder => "Programar recordatorio",
        _ => "Propuesta del agente"
    };

    /// <summary>Pantalla donde queda el registro creado, para enlazarla tras aprobar.</summary>
    public static string ResultRoute(AgentWriteProposalKind kind, Guid resultPublicId) => kind switch
    {
        AgentWriteProposalKind.JournalEntryDraft => $"/polizas/{resultPublicId}",
        AgentWriteProposalKind.Party => "/maestros?tab=parties",
        AgentWriteProposalKind.Reminder => "/recordatorios",
        _ => "/panel"
    };
}

/// <summary>La propuesta no existe para esta empresa+usuario (o es de otra: no se confirma).</summary>
public sealed class AgentWriteProposalNotFoundException()
    : Exception("La propuesta no existe en la empresa activa.");

/// <summary>El contenido de la tarjeta no es válido; el mensaje dice qué corregir.</summary>
public sealed class AgentWriteProposalValidationException(string message) : Exception(message);

/// <summary>
/// La propuesta ya no admite esa acción (rechazada, vencida, aprobada o en
/// ejecución por otra aprobación simultánea). Es conflicto, no error de datos.
/// </summary>
public sealed class AgentWriteProposalConflictException(string message) : Exception(message);

/// <summary>
/// Al aprobar, el servicio existente rechazó la creación con sus validaciones
/// normales. La tarjeta sigue pendiente con el motivo para editar y reintentar.
/// </summary>
public sealed class AgentWriteProposalExecutionException(string message) : Exception(message);

/// <summary>Qué pasó con una propuesta, para la auditoría.</summary>
public enum AgentWriteProposalAuditOutcome
{
    Proposed,
    Edited,
    Approved,
    Rejected,
    Expired,
    ExecutionFailed,
    Denied
}

/// <summary>
/// Auditoría de una propuesta: quién propuso, quién resolvió, qué herramienta
/// y tipo, cómo terminó y qué registro nació. Sin el payload (trae cifras y
/// nombres; el payload auditable es la propia fila de la propuesta).
/// </summary>
public sealed record AgentWriteProposalAudit(
    long CompanyId,
    long ProposedByUserId,
    long? ResolvedByUserId,
    Guid ProposalPublicId,
    string ToolName,
    string Kind,
    AgentWriteProposalAuditOutcome Outcome,
    Guid? ResultPublicId,
    DateTimeOffset OccurredAt);

public interface IAgentWriteProposalAuditWriter
{
    void Record(AgentWriteProposalAudit audit);
}
