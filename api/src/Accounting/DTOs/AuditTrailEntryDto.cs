namespace Accounting.DTOs;

public sealed record AuditTrailEntryDto(
    Guid PublicId,
    string Operation,
    string Actor,
    DateTimeOffset OccurredAt,
    string? Notes,
    Guid? JournalEntryPublicId,
    Guid? AccountingPeriodPublicId,
    Guid? PeriodReopenRequestPublicId,
    Guid? AccountPublicId,
    Guid? CostCenterPublicId,
    Guid? PartyPublicId,
    Guid? VoucherTypePublicId,
    Guid? FiscalYearClosingPublicId = null);
