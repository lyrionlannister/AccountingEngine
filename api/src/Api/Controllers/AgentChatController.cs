using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Accounting.Ai.Chat;
using Accounting.Ai.Proposals;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Api.Controllers;

/// <summary>
/// Chat del agente de IA en la empresa activa. La empresa sale de la ruta y se
/// resuelve contra la membresía (CompanyContextFilter): sin membresía, 404.
/// Las conversaciones son del usuario que las creó. Enviar un mensaje lleva
/// rate limit propio además del global, porque cada turno cuesta proveedor.
/// </summary>
[ApiController]
[Authorize]
[Tags("AgentChat")]
[Route("api/companies/{companyPublicId:guid}/agent-chat")]
public sealed class AgentChatController(AgentChatService chat, AgentWriteProposalService proposals) : ControllerBase
{
    /// <summary>Disponible o motivo claro (sin proveedor, país, rol) y consumo del mes.</summary>
    [HttpGet("status")]
    public async Task<ActionResult<AgentChatStatusDto>> Status(CancellationToken ct) =>
        Ok(await chat.GetStatusAsync(ct));

    [HttpGet("conversations")]
    public async Task<ActionResult<IReadOnlyList<AgentConversationDto>>> ListConversations(CancellationToken ct) =>
        Ok(await chat.ListConversationsAsync(ct));

    [HttpPost("conversations")]
    public async Task<ActionResult<AgentConversationDto>> CreateConversation(
        [FromBody] CreateConversationBody? body, CancellationToken ct) =>
        Ok(await chat.CreateConversationAsync(body?.Title, ct));

    [HttpGet("conversations/{publicId:guid}")]
    public async Task<ActionResult<AgentConversationDetailDto>> GetConversation(Guid publicId, CancellationToken ct) =>
        Ok(await chat.GetConversationAsync(publicId, ct));

    /// <summary>Primer mensaje: crea la conversación y corre el turno.</summary>
    [HttpPost("messages")]
    [EnableRateLimiting("agent-chat")]
    public async Task<ActionResult<AgentChatTurnDto>> SendFirst(
        [FromBody] SendMessageBody body, CancellationToken ct) =>
        Ok(await chat.SendAsync(null, body.ToInput(IdempotencyKey()), ct));

    /// <summary>Mensaje en una conversación existente del usuario.</summary>
    [HttpPost("conversations/{publicId:guid}/messages")]
    [EnableRateLimiting("agent-chat")]
    public async Task<ActionResult<AgentChatTurnDto>> Send(
        Guid publicId, [FromBody] SendMessageBody body, CancellationToken ct) =>
        Ok(await chat.SendAsync(publicId, body.ToInput(IdempotencyKey()), ct));

    /// <summary>Tarjetas pendientes de aprobación del usuario en la empresa activa.</summary>
    [HttpGet("proposals")]
    public async Task<ActionResult<IReadOnlyList<AgentWriteProposalCardDto>>> ListProposals(CancellationToken ct) =>
        Ok(await proposals.ListPendingAsync(ct));

    [HttpGet("proposals/{publicId:guid}")]
    public async Task<ActionResult<AgentWriteProposalCardDto>> GetProposal(Guid publicId, CancellationToken ct) =>
        Ok(await proposals.GetAsync(publicId, ct));

    /// <summary>Edita el contenido de la tarjeta pendiente; no crea nada.</summary>
    [HttpPut("proposals/{publicId:guid}")]
    public async Task<ActionResult<AgentWriteProposalCardDto>> EditProposal(
        Guid publicId, [FromBody] ProposalPayloadBody body, CancellationToken ct) =>
        Ok(await proposals.EditAsync(publicId, body.Payload, ct));

    /// <summary>
    /// Aprueba la tarjeta y crea el registro con el servicio existente. Puede
    /// traer el contenido editado para editar y aprobar en la misma llamada.
    /// Aprobar dos veces devuelve la misma tarjeta sin crear otro registro.
    /// </summary>
    [HttpPost("proposals/{publicId:guid}/approve")]
    public async Task<ActionResult<AgentWriteProposalCardDto>> ApproveProposal(
        Guid publicId, [FromBody] ProposalPayloadBody? body, CancellationToken ct) =>
        Ok(await proposals.ApproveAsync(publicId, body?.Payload, ct));

    /// <summary>Rechaza la tarjeta; no se crea nada.</summary>
    [HttpPost("proposals/{publicId:guid}/reject")]
    public async Task<ActionResult<AgentWriteProposalCardDto>> RejectProposal(Guid publicId, CancellationToken ct) =>
        Ok(await proposals.RejectAsync(publicId, ct));

    private string? IdempotencyKey() =>
        Request.Headers.TryGetValue("Idempotency-Key", out var value) ? value.ToString() : null;

    public sealed record CreateConversationBody([MaxLength(120)] string? Title);

    /// <summary>
    /// Contenido editable de la tarjeta, con la misma forma que propuso el
    /// modelo. Se valida en el servicio con lista blanca por tipo; un campo
    /// fuera de la forma se rechaza, nunca se ignora.
    /// </summary>
    public sealed record ProposalPayloadBody(JsonElement Payload);

    public sealed record SendMessageBody(
        [Required, MaxLength(20000)] string Message,
        ScreenContextBody? ScreenContext = null)
    {
        public AgentChatSendInput ToInput(string? idempotencyKey) => new(
            Message,
            ScreenContext is null ? null : new AgentScreenContext(
                ScreenContext.Route, ScreenContext.Label, ScreenContext.EntityType,
                ScreenContext.EntityPublicId, ScreenContext.PeriodPublicId),
            idempotencyKey);
    }

    /// <summary>Contexto de pantalla: dato validado en el servicio, nunca instrucción.</summary>
    public sealed record ScreenContextBody(
        [Required, MaxLength(200)] string Route,
        [MaxLength(120)] string? Label = null,
        [MaxLength(40)] string? EntityType = null,
        Guid? EntityPublicId = null,
        Guid? PeriodPublicId = null);
}
