namespace Accounting.Domain.Enums;

public enum AuditOperation
{
    JournalEntryPosted,
    JournalEntryReversed,
    JournalEntryDraftCreated,
    JournalEntryDraftUpdated,
    JournalEntryDraftVoided,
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
    FiscalYearClosed,
    AccountUpdated,
    AccountDeactivated,
    AccountActivated,
    CostCenterUpdated,
    CostCenterDeactivated,
    CostCenterActivated,
    PartyUpdated,
    PartyDeactivated,
    PartyActivated,
    VoucherTypeUpdated,
    VoucherTypeDeactivated,
    VoucherTypeActivated
}
