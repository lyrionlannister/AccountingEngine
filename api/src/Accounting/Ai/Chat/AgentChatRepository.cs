using Accounting.Domain.Ai;
using Accounting.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Accounting.Ai.Chat;

/// <summary>
/// Persistencia del chat del agente. Todo el SQL/EF vive aquí; el servicio
/// habla con esta interfaz. Cada consulta filtra explícito por empresa (y por
/// usuario donde aplica), además del filtro global por empresa y la política
/// RLS de las tablas: lo de otra empresa u otro usuario responde no
/// encontrado, nunca confirma que existe.
/// </summary>
public interface IAgentChatRepository
{
    Task<AgentConversation?> FindConversationAsync(long companyId, long userId, Guid publicId, CancellationToken ct);
    Task<AgentConversation?> FindConversationByIdAsync(long companyId, long userId, long conversationId, CancellationToken ct);
    Task<IReadOnlyList<AgentConversation>> ListConversationsAsync(long companyId, long userId, int take, CancellationToken ct);
    Task AddConversationAsync(AgentConversation conversation, CancellationToken ct);

    /// <summary>Últimos mensajes de la conversación, en orden cronológico, para mostrar.</summary>
    Task<IReadOnlyList<AgentMessage>> ListMessagesAsync(long conversationId, int take, CancellationToken ct);

    /// <summary>Historial para el modelo: solo texto de usuario/asistente, últimos <paramref name="take"/>.</summary>
    Task<IReadOnlyList<AgentMessage>> ListHistoryAsync(long conversationId, int take, long? beforeMessageId, CancellationToken ct);

    Task AddMessageAsync(AgentMessage message, CancellationToken ct);
    Task AddMessagesAsync(IReadOnlyList<AgentMessage> messages, CancellationToken ct);
    Task<AgentMessage?> FindUserMessageByIdempotencyKeyAsync(long companyId, long userId, string key, CancellationToken ct);
    Task<AgentMessage?> FindReplyAsync(long userMessageId, CancellationToken ct);

    /// <summary>
    /// Reserva consumo antes de llamar al proveedor, atómico por empresa:
    /// suma lo confirmado más las reservas vigentes y solo inserta la reserva
    /// si cabe en el límite mensual y en el de la conversación. Devuelve
    /// false sin insertar si no cabe (falla cerrado). La llamada de red va
    /// fuera de esta transacción corta; al volver se confirma o se reversa.
    /// </summary>
    Task<bool> TryReserveUsageAsync(AgentUsageEntry entry, long monthlyLimit, long conversationLimit,
        DateTimeOffset monthStartUtc, DateTimeOffset monthEndUtc, DateTimeOffset now,
        TimeSpan reservationWindow, CancellationToken ct);

    Task SaveUsageAsync(CancellationToken ct);
    Task<AgentUsageTotals> GetMonthlyUsageAsync(long companyId, DateTimeOffset monthStartUtc,
        DateTimeOffset monthEndUtc, DateTimeOffset now, TimeSpan reservationWindow, CancellationToken ct);
    Task SaveAsync(CancellationToken ct);
}

public sealed class AgentChatRepository(AppDbContext db) : IAgentChatRepository
{
    public Task<AgentConversation?> FindConversationAsync(long companyId, long userId, Guid publicId, CancellationToken ct) =>
        db.AgentConversations.FirstOrDefaultAsync(
            c => c.CompanyId == companyId && c.UserId == userId && c.PublicId == publicId, ct);

    public Task<AgentConversation?> FindConversationByIdAsync(
        long companyId, long userId, long conversationId, CancellationToken ct) =>
        db.AgentConversations.FirstOrDefaultAsync(
            c => c.CompanyId == companyId && c.UserId == userId && c.Id == conversationId, ct);

    public async Task<IReadOnlyList<AgentConversation>> ListConversationsAsync(
        long companyId, long userId, int take, CancellationToken ct) =>
        await db.AgentConversations.AsNoTracking()
            .Where(c => c.CompanyId == companyId && c.UserId == userId)
            .OrderByDescending(c => c.UpdatedAt)
            .Take(Math.Clamp(take, 1, 100))
            .ToListAsync(ct);

    public async Task AddConversationAsync(AgentConversation conversation, CancellationToken ct)
    {
        db.AgentConversations.Add(conversation);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<AgentMessage>> ListMessagesAsync(long conversationId, int take, CancellationToken ct)
    {
        var latest = await db.AgentMessages.AsNoTracking()
            .Where(m => m.ConversationId == conversationId)
            .OrderByDescending(m => m.Id)
            .Take(Math.Clamp(take, 1, 500))
            .ToListAsync(ct);
        latest.Reverse();
        return latest;
    }

    public async Task<IReadOnlyList<AgentMessage>> ListHistoryAsync(
        long conversationId, int take, long? beforeMessageId, CancellationToken ct)
    {
        var query = db.AgentMessages.AsNoTracking()
            .Where(m => m.ConversationId == conversationId
                && (m.Role == AgentMessageRole.User || m.Role == AgentMessageRole.Assistant)
                && m.Content != null && m.Content != string.Empty);
        if (beforeMessageId is { } before)
            query = query.Where(m => m.Id < before);
        var latest = await query.OrderByDescending(m => m.Id)
            .Take(Math.Clamp(take, 1, 200))
            .ToListAsync(ct);
        latest.Reverse();
        return latest;
    }

    public async Task AddMessageAsync(AgentMessage message, CancellationToken ct)
    {
        db.AgentMessages.Add(message);
        await db.SaveChangesAsync(ct);
    }

    public async Task AddMessagesAsync(IReadOnlyList<AgentMessage> messages, CancellationToken ct)
    {
        db.AgentMessages.AddRange(messages);
        await db.SaveChangesAsync(ct);
    }

    public Task<AgentMessage?> FindUserMessageByIdempotencyKeyAsync(
        long companyId, long userId, string key, CancellationToken ct) =>
        db.AgentMessages.AsNoTracking().FirstOrDefaultAsync(m =>
            m.CompanyId == companyId && m.UserId == userId
            && m.Role == AgentMessageRole.User && m.IdempotencyKey == key, ct);

    public Task<AgentMessage?> FindReplyAsync(long userMessageId, CancellationToken ct) =>
        db.AgentMessages.AsNoTracking().FirstOrDefaultAsync(
            m => m.Role == AgentMessageRole.Assistant && m.ReplyToMessageId == userMessageId, ct);

    public async Task<bool> TryReserveUsageAsync(AgentUsageEntry entry, long monthlyLimit, long conversationLimit,
        DateTimeOffset monthStartUtc, DateTimeOffset monthEndUtc, DateTimeOffset now,
        TimeSpan reservationWindow, CancellationToken ct)
    {
        // Transacción corta con bloqueo consultivo por empresa: dos turnos en
        // paralelo de la misma empresa no pueden reservar a la vez y pasarse
        // del límite entre los dos. La red (proveedor) queda fuera.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var key = $"agente_consumo:{entry.CompanyId}";
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);

        var monthlyUsed = await CountedTokensAsync(
            db.AgentUsageEntries.Where(e => e.CompanyId == entry.CompanyId
                && e.CreatedAt >= monthStartUtc && e.CreatedAt < monthEndUtc), now, reservationWindow, ct);
        if (monthlyUsed + entry.ReservedTokens > monthlyLimit)
            return false;

        var conversationUsed = await CountedTokensAsync(
            db.AgentUsageEntries.Where(e => e.ConversationId == entry.ConversationId), now, reservationWindow, ct);
        if (conversationUsed + entry.ReservedTokens > conversationLimit)
            return false;

        db.AgentUsageEntries.Add(entry);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }

    public Task SaveUsageAsync(CancellationToken ct) => db.SaveChangesAsync(ct);

    public async Task<AgentUsageTotals> GetMonthlyUsageAsync(long companyId, DateTimeOffset monthStartUtc,
        DateTimeOffset monthEndUtc, DateTimeOffset now, TimeSpan reservationWindow, CancellationToken ct)
    {
        var counted = Counted(db.AgentUsageEntries.Where(e => e.CompanyId == companyId
            && e.CreatedAt >= monthStartUtc && e.CreatedAt < monthEndUtc), now, reservationWindow);
        var tokens = await counted.SumAsync(
            e => (long)(e.Status == AgentUsageStatus.Confirmed ? e.InputTokens + e.OutputTokens : e.ReservedTokens), ct);
        var calls = await counted.LongCountAsync(ct);
        var toolCalls = await counted.SumAsync(e => (long)e.ToolCallCount, ct);
        return new AgentUsageTotals(tokens, calls, toolCalls);
    }

    public Task SaveAsync(CancellationToken ct) => db.SaveChangesAsync(ct);

    /// <summary>Filas que cuentan contra el límite: confirmadas y reservas aún vigentes.</summary>
    private static IQueryable<AgentUsageEntry> Counted(
        IQueryable<AgentUsageEntry> query, DateTimeOffset now, TimeSpan reservationWindow)
    {
        var reservedSince = now - reservationWindow;
        return query.Where(e => e.Status == AgentUsageStatus.Confirmed
            || (e.Status == AgentUsageStatus.Reserved && e.CreatedAt > reservedSince));
    }

    private static Task<long> CountedTokensAsync(
        IQueryable<AgentUsageEntry> query, DateTimeOffset now, TimeSpan reservationWindow, CancellationToken ct) =>
        Counted(query, now, reservationWindow).SumAsync(
            e => (long)(e.Status == AgentUsageStatus.Confirmed ? e.InputTokens + e.OutputTokens : e.ReservedTokens), ct);
}
