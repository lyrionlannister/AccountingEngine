namespace Accounting.DTOs;

public sealed record JournalEntryLineDto(
    Guid AccountPublicId,
    string AccountCode,
    Guid? CostCenterPublicId,
    Guid? PartyPublicId,
    string CurrencyCode,
    decimal DebitAmount,
    decimal CreditAmount,
    string? Description,
    string AccountName);

public sealed record JournalEntryDetailDto(
    Guid PublicId,
    Guid VoucherTypePublicId,
    string VoucherTypeCode,
    Guid AccountingPeriodPublicId,
    string AccountingPeriodName,
    DateOnly EntryDate,
    long? SequenceNumber,
    string Status,
    string Description,
    string? SourceModule,
    string? SourceReference,
    Guid? ReversalOfEntryPublicId,
    DateTimeOffset? PostedAt,
    string? PostedBy,
    IReadOnlyList<JournalEntryLineDto> Lines);
