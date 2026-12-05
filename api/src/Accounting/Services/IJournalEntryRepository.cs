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
}
