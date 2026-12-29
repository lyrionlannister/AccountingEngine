using Accounting.Domain;
using Accounting.Domain.Enums;
using Accounting.Models;

namespace Accounting.Services;

public interface IJournalEntryRepository
{
    Task<JournalEntry?> FindByIdAsync(long companyId, long id, CancellationToken cancellationToken);

    Task<(IReadOnlyList<JournalEntryListItem> Items, int TotalItems)> ListAsync(
        long companyId, long? periodId, long? voucherTypeId, JournalEntryStatus? status, DateOnly? from, DateOnly? to,
        long? accountId, string? q, int page, int pageSize, CancellationToken cancellationToken);

    Task<JournalEntry?> FindByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken);

    Task<JournalEntry?> FindBySourceAsync(long companyId, string? sourceModule, string sourceReference, CancellationToken cancellationToken);

    Task<bool> HasDraftEntriesAsync(long companyId, long accountingPeriodId, CancellationToken cancellationToken);

    Task AddAsync(JournalEntry entry, CancellationToken cancellationToken);

    Task AddWithAutomaticSequenceAsync(JournalEntry entry, Action<long> onSequenceReserved, CancellationToken cancellationToken);

    /// <summary>Guarda un borrador nuevo con su período bloqueado y abierto: un borrador bloquea el cierre.</summary>
    Task AddDraftAsync(JournalEntry entry, CancellationToken cancellationToken);

    /// <summary>
    /// Guarda el reemplazo de un borrador: bloquea el período destino (debe estar abierto) y la fila del
    /// asiento (debe seguir en borrador en la base) y borra las líneas retiradas en la misma transacción.
    /// </summary>
    Task UpdateDraftAsync(JournalEntry entry, IReadOnlyList<JournalEntryLine> removedLines, CancellationToken cancellationToken);

    /// <summary>
    /// Contabiliza un borrador ya numerado a mano y marcado contabilizado: bloquea período y fila, exige que
    /// en la base siga en borrador y en ese período, guarda y refresca saldos en la misma transacción.
    /// </summary>
    Task PostDraftAsync(JournalEntry entry, CancellationToken cancellationToken);

    /// <summary>Igual que <see cref="PostDraftAsync"/>, reservando el consecutivo automático bajo bloqueo.</summary>
    Task PostDraftWithAutomaticSequenceAsync(JournalEntry entry, Action<long> onSequenceReserved, CancellationToken cancellationToken);

    /// <summary>
    /// Descarta un borrador ya marcado anulado. Devuelve false si en la base ya estaba anulado (reintento
    /// idempotente) y lanza si ya estaba contabilizado. No exige período abierto: descartar siempre se puede.
    /// </summary>
    Task<bool> VoidDraftAsync(JournalEntry entry, CancellationToken cancellationToken);
}
