using Accounting.Domain.Enums;

namespace Accounting.Models;

public sealed record JournalEntryListItem(
    Guid PublicId,
    string VoucherTypeCode,
    DateOnly EntryDate,
    long? SequenceNumber,
    JournalEntryStatus Status,
    string Description,
    string? SourceModule,
    string? SourceReference);
