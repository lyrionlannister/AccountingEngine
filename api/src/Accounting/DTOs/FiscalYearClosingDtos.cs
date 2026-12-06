namespace Accounting.DTOs;

public sealed record CloseFiscalYearRequest(int Year, Guid RetainedEarningsAccountPublicId, Guid VoucherTypePublicId, string ClosedBy);

public sealed record FiscalYearClosingDto(
    Guid PublicId,
    int Year,
    Guid RetainedEarningsAccountPublicId,
    string RetainedEarningsAccountCode,
    Guid AccountingPeriodPublicId,
    DateTimeOffset ClosedAt,
    string ClosedBy,
    IReadOnlyList<Guid> JournalEntryPublicIds);
