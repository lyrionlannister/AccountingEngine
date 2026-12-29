using Accounting.Domain.Ai;
using Accounting.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Accounting.Ai.Proposals;

/// <summary>
/// Persistencia de las tarjetas de aprobación. Todo el SQL/EF vive aquí; el
/// servicio habla con esta interfaz. Cada consulta filtra explícito por
/// empresa+usuario (además del filtro global por empresa y la política RLS):
/// la propuesta de otra empresa u otro usuario responde no encontrada, nunca
/// confirma que existe. Ni Admin ve ni aprueba tarjetas ajenas.
/// </summary>
public interface IAgentWriteProposalRepository
{
    Task AddAsync(AgentWriteProposal proposal, CancellationToken ct);

    Task<AgentWriteProposal?> FindAsync(long companyId, long userId, Guid publicId, CancellationToken ct);

    /// <summary>Tarjetas de una conversación, en orden de creación, para mostrarlas con el historial.</summary>
    Task<IReadOnlyList<AgentWriteProposal>> ListByConversationAsync(
        long companyId, long userId, long conversationId, CancellationToken ct);

    /// <summary>Tarjetas que nacieron de un mensaje de usuario (replay idempotente del turno).</summary>
    Task<IReadOnlyList<AgentWriteProposal>> ListBySourceMessageAsync(
        long companyId, long userId, long sourceMessageId, CancellationToken ct);

    /// <summary>Pendientes del usuario en la empresa, de la que vence antes a la que vence después.</summary>
    Task<IReadOnlyList<AgentWriteProposal>> ListPendingAsync(long companyId, long userId, int take, CancellationToken ct);

    /// <summary>
    /// Reclamo atómico de ejecución: pasa la tarjeta a «ejecutando» solo si
    /// sigue pendiente (o si el reclamo anterior quedó abandonado antes de
    /// <paramref name="staleBefore"/>). Dos aprobaciones simultáneas no pueden
    /// ganar las dos: la actualización condicional es la autoridad, no una
    /// lectura previa. Devuelve false sin tocar nada si perdió la carrera.
    /// </summary>
    Task<bool> TryClaimAsync(
        long companyId, long userId, Guid publicId, DateTimeOffset now, DateTimeOffset staleBefore,
        CancellationToken ct);

    Task SaveAsync(CancellationToken ct);
}

public sealed class AgentWriteProposalRepository(AppDbContext db) : IAgentWriteProposalRepository
{
    public async Task AddAsync(AgentWriteProposal proposal, CancellationToken ct)
    {
        db.AgentWriteProposals.Add(proposal);
        await db.SaveChangesAsync(ct);
    }

    public Task<AgentWriteProposal?> FindAsync(long companyId, long userId, Guid publicId, CancellationToken ct) =>
        db.AgentWriteProposals.FirstOrDefaultAsync(
            p => p.CompanyId == companyId && p.UserId == userId && p.PublicId == publicId, ct);

    public async Task<IReadOnlyList<AgentWriteProposal>> ListByConversationAsync(
        long companyId, long userId, long conversationId, CancellationToken ct) =>
        await db.AgentWriteProposals.AsNoTracking()
            .Where(p => p.CompanyId == companyId && p.UserId == userId && p.ConversationId == conversationId)
            .OrderBy(p => p.Id)
            .Take(200)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<AgentWriteProposal>> ListBySourceMessageAsync(
        long companyId, long userId, long sourceMessageId, CancellationToken ct) =>
        await db.AgentWriteProposals.AsNoTracking()
            .Where(p => p.CompanyId == companyId && p.UserId == userId && p.SourceMessageId == sourceMessageId)
            .OrderBy(p => p.Id)
            .Take(50)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<AgentWriteProposal>> ListPendingAsync(
        long companyId, long userId, int take, CancellationToken ct) =>
        await db.AgentWriteProposals.AsNoTracking()
            .Where(p => p.CompanyId == companyId && p.UserId == userId
                && p.Status == AgentWriteProposalStatus.Pending)
            .OrderBy(p => p.ExpiresAt)
            .Take(Math.Clamp(take, 1, 100))
            .ToListAsync(ct);

    public async Task<bool> TryClaimAsync(
        long companyId, long userId, Guid publicId, DateTimeOffset now, DateTimeOffset staleBefore,
        CancellationToken ct)
    {
        var updated = await db.AgentWriteProposals
            .Where(p => p.CompanyId == companyId && p.UserId == userId && p.PublicId == publicId
                && (p.Status == AgentWriteProposalStatus.Pending
                    || (p.Status == AgentWriteProposalStatus.Executing && p.ClaimedAt < staleBefore)))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(p => p.Status, AgentWriteProposalStatus.Executing)
                .SetProperty(p => p.ClaimedAt, now), ct);
        return updated == 1;
    }

    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
