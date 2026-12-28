namespace Accounting.Domain.Enums;

public enum AuditOperation
{
    JournalEntryPosted,
    JournalEntryReversed,
    PeriodClosed,
    PeriodReopenRequested,
    PeriodReopenResolved,
    AccountBalanceRecalculated,
    AccountCreated,
    CostCenterCreated,
    PartyCreated,
    VoucherTypeCreated,
    AccountingPeriodCreated,
    OpeningBalanceCreated,
    OpeningBalanceCorrected,
    FiscalYearClosed
}
