namespace Accounting.DTOs;

public sealed record JournalEntryListItemDto(
    Guid PublicId,
    string VoucherTypeCode,
    DateOnly EntryDate,
    long? SequenceNumber,
    string Status,
    string Description,
    string? SourceModule,
    string? SourceReference);
