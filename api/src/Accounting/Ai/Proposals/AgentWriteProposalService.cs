using System.Text.Json;
using Accounting.Ai.Chat;
using Accounting.Ai.Tools;
using Accounting.Domain;
using Accounting.Domain.Ai;
using Accounting.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Shared;

namespace Accounting.Ai.Proposals;

/// <summary>
/// Escritura con aprobación humana (pieza 4): el modelo propone y aquí nace
/// una tarjeta persistida en estado pendiente que no crea nada; la persona
/// la edita, la aprueba o la rechaza por API, y solo al aprobar se ejecuta el
/// servicio existente con sus validaciones normales. La IA propone, el motor
/// dispone — y la persona confirma.
///
/// Aislamiento y permisos en capas: la tarjeta es de empresa+usuario (otra
/// empresa u otro usuario responde 404, ni Admin aprueba tarjetas ajenas), el
/// rol se cruza con el permiso del tipo en cada acción (Viewer nunca escribe;
/// el tercero exige Admin igual que su pantalla) y el servicio de dominio
/// vuelve a exigir su rol al crear. Solo Colombia, como el chat.
///
/// Idempotencia: aprobar dos veces devuelve la misma tarjeta aprobada sin
/// crear otro registro; el reclamo atómico del repositorio hace que dos
/// aprobaciones simultáneas no ejecuten dos veces. Si la creación falla por
/// validación, la tarjeta vuelve a pendiente con el motivo para editarla.
/// </summary>
public sealed class AgentWriteProposalService(
    IAgentWriteProposalRepository repository,
    IAgentWriteProposalExecutor executor,
    ICurrentCompanyContext currentCompany,
    IOptions<AgentWriteProposalOptions> options,
    TimeProvider timeProvider,
    IAgentWriteProposalAuditWriter auditWriter)
{
    private readonly AgentWriteProposalOptions _options = options.Value;

    /// <summary>
    /// Nace la tarjeta pendiente desde una herramienta de escritura. Valida
    /// forma, referencias y permiso, pero no crea ningún registro de negocio.
    /// </summary>
    public async Task<AgentWriteProposalCardDto> ProposeAsync(
        AgentWriteProposalKind kind, string toolName, JsonElement payload,
        long? conversationId, long? sourceMessageId, CancellationToken ct)
    {
        RequireColombia();
        RequirePermission(kind);
        ValidateOptions();
        var now = timeProvider.GetUtcNow();
        var payloadJson = AgentWriteProposalPayloads.Normalize(kind, payload, now);
        await executor.ValidateReferencesAsync(kind, payloadJson, ct);
        var summary = AgentWriteProposalPayloads.Summarize(kind, payloadJson, now);

        var proposal = AgentWriteProposal.Create(
            currentCompany.CompanyId, currentCompany.UserId, conversationId, sourceMessageId,
            kind, toolName, payloadJson, summary, now, now.AddHours(_options.ExpiryHours));
        await repository.AddAsync(proposal, ct);
        Audit(proposal, AgentWriteProposalAuditOutcome.Proposed, resolvedByUserId: null);
        return ToCard(proposal, conversationPublicId: null);
    }

    public async Task<AgentWriteProposalCardDto> GetAsync(Guid publicId, CancellationToken ct)
    {
        var proposal = await RequireProposalAsync(publicId, ct);
        await ExpireIfDueAsync(proposal, ct);
        return ToCard(proposal, conversationPublicId: null);
    }

    public async Task<IReadOnlyList<AgentWriteProposalCardDto>> ListPendingAsync(CancellationToken ct)
    {
        RequireColombia();
        var pending = await repository.ListPendingAsync(
            currentCompany.CompanyId, currentCompany.UserId, take: 50, ct);
        var cards = new List<AgentWriteProposalCardDto>();
        foreach (var proposal in pending)
        {
            // Las vencidas no se muestran como pendientes: se marcan al leer.
            if (proposal.IsExpiredAt(timeProvider.GetUtcNow()))
            {
                var tracked = await RequireProposalAsync(proposal.PublicId, ct);
                await ExpireIfDueAsync(tracked, ct);
                continue;
            }
            cards.Add(ToCard(proposal, conversationPublicId: null));
        }
        return cards;
    }

    /// <summary>Tarjetas de una conversación para el historial del chat, con vencimiento aplicado.</summary>
    public async Task<IReadOnlyList<AgentWriteProposalCardDto>> ListByConversationAsync(
        long conversationId, Guid conversationPublicId, CancellationToken ct)
    {
        var proposals = await repository.ListByConversationAsync(
            currentCompany.CompanyId, currentCompany.UserId, conversationId, ct);
        var cards = new List<AgentWriteProposalCardDto>();
        foreach (var proposal in proposals)
        {
            if (proposal.IsExpiredAt(timeProvider.GetUtcNow()))
            {
                var tracked = await RequireProposalAsync(proposal.PublicId, ct);
                await ExpireIfDueAsync(tracked, ct);
                cards.Add(ToCard(tracked, conversationPublicId));
            }
            else
            {
                cards.Add(ToCard(proposal, conversationPublicId));
            }
        }
        return cards;
    }

    /// <summary>Tarjetas del turno reenviado por idempotencia: la misma respuesta, sin proponer de nuevo.</summary>
    public async Task<IReadOnlyList<AgentWriteProposalCardDto>> ListBySourceMessageAsync(
        long sourceMessageId, Guid conversationPublicId, CancellationToken ct)
    {
        var proposals = await repository.ListBySourceMessageAsync(
            currentCompany.CompanyId, currentCompany.UserId, sourceMessageId, ct);
        return proposals.Select(p => ToCard(p, conversationPublicId)).ToList();
    }

    /// <summary>Edita el contenido de la tarjeta pendiente con la misma validación de la propuesta.</summary>
    public async Task<AgentWriteProposalCardDto> EditAsync(
        Guid publicId, JsonElement payload, CancellationToken ct)
    {
        var proposal = await RequireProposalAsync(publicId, ct);
        RequirePermission(proposal.Kind);
        await ExpireIfDueAsync(proposal, ct);
        EnsurePending(proposal, "editar");
        var now = timeProvider.GetUtcNow();
        var payloadJson = AgentWriteProposalPayloads.Normalize(proposal.Kind, payload, now);
        await executor.ValidateReferencesAsync(proposal.Kind, payloadJson, ct);
        proposal.Edit(payloadJson, AgentWriteProposalPayloads.Summarize(proposal.Kind, payloadJson, now), now);
        await repository.SaveAsync(ct);
        Audit(proposal, AgentWriteProposalAuditOutcome.Edited, currentCompany.UserId);
        return ToCard(proposal, conversationPublicId: null);
    }

    /// <summary>
    /// Aprueba y crea. Con <paramref name="editedPayload"/> la edición y la
    /// aprobación van en la misma llamada («editar y aprobar» de la tarjeta).
    /// Doble aprobación: la segunda devuelve la tarjeta ya aprobada sin crear
    /// otro registro. Si el servicio rechaza la creación, la tarjeta vuelve a
    /// pendiente con el motivo y se responde el error en español.
    /// </summary>
    public async Task<AgentWriteProposalCardDto> ApproveAsync(
        Guid publicId, JsonElement? editedPayload, CancellationToken ct)
    {
        var proposal = await RequireProposalAsync(publicId, ct);
        RequirePermission(proposal.Kind);
        await ExpireIfDueAsync(proposal, ct);

        if (proposal.Status == AgentWriteProposalStatus.Approved)
            return ToCard(proposal, conversationPublicId: null);
        if (proposal.Status == AgentWriteProposalStatus.Rejected)
            throw new AgentWriteProposalConflictException(
                "Esta propuesta ya fue rechazada; no se puede aprobar. Pídele al agente una nueva.");
        if (proposal.Status == AgentWriteProposalStatus.Expired)
            throw new AgentWriteProposalConflictException(
                "Esta propuesta venció sin aprobarse; no se creó nada. Pídele al agente una nueva.");

        var now = timeProvider.GetUtcNow();
        if (editedPayload is { } payload)
        {
            EnsurePending(proposal, "editar");
            var payloadJson = AgentWriteProposalPayloads.Normalize(proposal.Kind, payload, now);
            await executor.ValidateReferencesAsync(proposal.Kind, payloadJson, ct);
            proposal.Edit(payloadJson,
                AgentWriteProposalPayloads.Summarize(proposal.Kind, payloadJson, now), now);
            await repository.SaveAsync(ct);
            Audit(proposal, AgentWriteProposalAuditOutcome.Edited, currentCompany.UserId);
        }
        else
        {
            // Revalidar la forma guardada con la hora actual: un recordatorio
            // cuya hora ya pasó no se programa aunque la tarjeta siga vigente.
            var payloadJson = AgentWriteProposalPayloads.Normalize(
                proposal.Kind, ParsePayload(proposal), now);
            if (payloadJson != proposal.PayloadJson)
                proposal.Edit(payloadJson,
                    AgentWriteProposalPayloads.Summarize(proposal.Kind, payloadJson, now), now);
        }

        var claimed = await repository.TryClaimAsync(
            currentCompany.CompanyId, currentCompany.UserId, publicId, now,
            now.AddMinutes(-Math.Max(1, _options.ClaimStaleMinutes)), ct);
        if (!claimed)
        {
            // Otra aprobación simultánea ganó el reclamo (o ya resolvió):
            // se relee el estado real y se responde sin ejecutar nada.
            var current = await RequireProposalAsync(publicId, ct);
            if (current.Status == AgentWriteProposalStatus.Approved)
                return ToCard(current, conversationPublicId: null);
            throw new AgentWriteProposalConflictException(
                "Esta propuesta se está aprobando en este momento. Espera unos segundos y revisa su estado.");
        }
        proposal.MarkExecuting(now);

        Guid resultPublicId;
        try
        {
            resultPublicId = await executor.ExecuteAsync(proposal, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var message = ExecutionErrorMessage(proposal.Kind, ex);
            proposal.MarkExecutionFailed(message);
            await repository.SaveAsync(CancellationToken.None);
            Audit(proposal, AgentWriteProposalAuditOutcome.ExecutionFailed, currentCompany.UserId);
            throw new AgentWriteProposalExecutionException(message);
        }

        proposal.MarkApproved(currentCompany.UserId, resultPublicId, timeProvider.GetUtcNow());
        await repository.SaveAsync(ct);
        Audit(proposal, AgentWriteProposalAuditOutcome.Approved, currentCompany.UserId);
        return ToCard(proposal, conversationPublicId: null);
    }

    /// <summary>Rechaza sin crear nada. Rechazar dos veces devuelve la misma tarjeta.</summary>
    public async Task<AgentWriteProposalCardDto> RejectAsync(Guid publicId, CancellationToken ct)
    {
        var proposal = await RequireProposalAsync(publicId, ct);
        RequirePermission(proposal.Kind);
        await ExpireIfDueAsync(proposal, ct);
        if (proposal.Status is AgentWriteProposalStatus.Rejected or AgentWriteProposalStatus.Expired)
            return ToCard(proposal, conversationPublicId: null);
        if (proposal.Status == AgentWriteProposalStatus.Approved)
            throw new AgentWriteProposalConflictException(
                "Esta propuesta ya fue aprobada y el registro ya existe; no se puede rechazar.");
        EnsurePending(proposal, "rechazar");
        proposal.Reject(currentCompany.UserId, timeProvider.GetUtcNow());
        await repository.SaveAsync(ct);
        Audit(proposal, AgentWriteProposalAuditOutcome.Rejected, currentCompany.UserId);
        return ToCard(proposal, conversationPublicId: null);
    }

    private async Task<AgentWriteProposal> RequireProposalAsync(Guid publicId, CancellationToken ct)
    {
        RequireColombia();
        return await repository.FindAsync(currentCompany.CompanyId, currentCompany.UserId, publicId, ct)
            ?? throw new AgentWriteProposalNotFoundException();
    }

    private async Task ExpireIfDueAsync(AgentWriteProposal proposal, CancellationToken ct)
    {
        if (!proposal.IsExpiredAt(timeProvider.GetUtcNow()))
            return;
        proposal.Expire(timeProvider.GetUtcNow());
        await repository.SaveAsync(ct);
        Audit(proposal, AgentWriteProposalAuditOutcome.Expired, resolvedByUserId: null);
    }

    private static void EnsurePending(AgentWriteProposal proposal, string action)
    {
        if (proposal.Status == AgentWriteProposalStatus.Pending)
            return;
        throw new AgentWriteProposalConflictException(proposal.Status switch
        {
            AgentWriteProposalStatus.Approved =>
                $"Esta propuesta ya fue aprobada; no se puede {action}.",
            AgentWriteProposalStatus.Rejected =>
                $"Esta propuesta ya fue rechazada; no se puede {action}.",
            AgentWriteProposalStatus.Expired =>
                $"Esta propuesta venció sin aprobarse; no se puede {action}. Pídele al agente una nueva.",
            _ => $"Esta propuesta se está ejecutando; no se puede {action} en este momento."
        });
    }

    /// <summary>
    /// Permiso por tipo, espejo de la pantalla que crea lo mismo: borrador y
    /// recordatorio Admin/Accountant, tercero solo Admin. Viewer nunca
    /// propone ni aprueba escritura por el agente.
    /// </summary>
    private void RequirePermission(AgentWriteProposalKind kind)
    {
        var permission = kind switch
        {
            AgentWriteProposalKind.JournalEntryDraft => AgentToolPermission.AccountingWrite,
            AgentWriteProposalKind.Party => AgentToolPermission.MastersWrite,
            AgentWriteProposalKind.Reminder => AgentToolPermission.RemindersWrite,
            _ => throw new AgentWriteProposalValidationException("Ese tipo de propuesta no existe.")
        };
        if (!AgentToolPermissions.IsAllowed(permission, currentCompany.Role))
            throw new InsufficientRoleException(
                currentCompany.Role, AgentToolPermissions.AllowedRoles(permission));
    }

    private void RequireColombia()
    {
        if (currentCompany.CountryCode != "CO")
            throw new AgentNotAvailableException(
                "El agente está disponible por ahora solo para empresas de Colombia.");
    }

    private void ValidateOptions()
    {
        if (_options.ExpiryHours <= 0 || _options.ClaimStaleMinutes <= 0)
            throw new AgentNotAvailableException(
                "La configuración del agente de IA no es válida en el servidor.");
    }

    private static JsonElement ParsePayload(AgentWriteProposal proposal) =>
        JsonDocument.Parse(proposal.PayloadJson).RootElement.Clone();

    /// <summary>
    /// Traduce el rechazo del servicio a un motivo en español para la tarjeta.
    /// Nunca filtra detalle interno ni mensajes en inglés del dominio.
    /// </summary>
    private static string ExecutionErrorMessage(AgentWriteProposalKind kind, Exception ex) => ex switch
    {
        AgentWriteProposalValidationException validation => validation.Message,
        InsufficientRoleException =>
            "Tu rol en esta empresa no tiene permiso para crear eso.",
        MasterDataCodeAlreadyExistsException duplicate =>
            $"Ya existe un tercero con el código '{duplicate.Code}' en esta empresa. Edita el código y reintenta.",
        AccountingPeriodClosedException =>
            "El periodo contable está cerrado; el borrador no se puede guardar ahí. Edita el periodo o la fecha.",
        JournalEntryLineReferenceNotFoundException =>
            "Una referencia de las líneas ya no existe en la empresa activa. Revisa la tarjeta y reintenta.",
        CurrencyNotBaseCurrencyException =>
            "Las líneas deben estar en la moneda base de la empresa (COP en Colombia).",
        JournalEntryMixedCurrenciesException =>
            "Todas las líneas deben estar en la misma moneda.",
        AmountExceedsCurrencyDecimalsException =>
            "Un importe trae más decimales de los que admite la moneda. Revisa las líneas.",
        ArgumentException =>
            "Los datos de la tarjeta no pasaron la validación. Revisa el contenido y reintenta.",
        _ => kind switch
        {
            AgentWriteProposalKind.JournalEntryDraft =>
                "No se pudo crear el borrador de comprobante. Revisa la tarjeta y reintenta; no se creó nada.",
            AgentWriteProposalKind.Party =>
                "No se pudo crear el tercero. Revisa la tarjeta y reintenta; no se creó nada.",
            _ => "No se pudo programar el recordatorio. Revisa la tarjeta y reintenta; no se creó nada."
        }
    };

    private void Audit(
        AgentWriteProposal proposal, AgentWriteProposalAuditOutcome outcome, long? resolvedByUserId) =>
        auditWriter.Record(new AgentWriteProposalAudit(
            proposal.CompanyId, proposal.UserId, resolvedByUserId, proposal.PublicId,
            proposal.ToolName, AgentWriteProposalNames.KindName(proposal.Kind), outcome,
            proposal.ResultPublicId, timeProvider.GetUtcNow()));

    private static AgentWriteProposalCardDto ToCard(AgentWriteProposal proposal, Guid? conversationPublicId) =>
        new(
            proposal.PublicId,
            AgentWriteProposalNames.KindName(proposal.Kind),
            proposal.ToolName,
            AgentWriteProposalNames.StatusName(proposal.Status),
            AgentWriteProposalNames.Title(proposal.Kind),
            proposal.Summary,
            ParsePayload(proposal),
            conversationPublicId,
            proposal.CreatedAt,
            proposal.ExpiresAt,
            proposal.ResolvedAt,
            proposal.ResultPublicId,
            proposal.ResultPublicId is { } resultId
                ? AgentWriteProposalNames.ResultRoute(proposal.Kind, resultId)
                : null,
            proposal.LastError);
}

/// <summary>Auditoría de propuestas en log estructurado, sin payload.</summary>
public sealed class LogAgentWriteProposalAuditWriter(ILogger<LogAgentWriteProposalAuditWriter> logger)
    : IAgentWriteProposalAuditWriter
{
    public void Record(AgentWriteProposalAudit audit) =>
        logger.LogInformation(
            "Propuesta del agente {ProposalPublicId} ({Kind}, herramienta {ToolName}) en empresa {CompanyId}, " +
            "propuesta por usuario {ProposedByUserId}, resuelta por {ResolvedByUserId}: {Outcome}, resultado {ResultPublicId}",
            audit.ProposalPublicId, audit.Kind, audit.ToolName, audit.CompanyId,
            audit.ProposedByUserId, audit.ResolvedByUserId, audit.Outcome, audit.ResultPublicId);
}
