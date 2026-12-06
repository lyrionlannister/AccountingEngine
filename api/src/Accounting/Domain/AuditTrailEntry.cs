using Accounting.Domain.Enums;

namespace Accounting.Domain;

public sealed class AuditTrailEntry
{
    public long Id { get; private set; }
    public Guid PublicId { get; private set; }
    public long CompanyId { get; private set; }
    public AuditOperation Operation { get; private set; }
    public string Actor { get; private set; } = string.Empty;
    public DateTimeOffset OccurredAt { get; private set; }
    public string? Notes { get; private set; }

    public long? JournalEntryId { get; private set; }
    public JournalEntry? JournalEntry { get; private set; }
    public long? AccountingPeriodId { get; private set; }
    public AccountingPeriod? AccountingPeriod { get; private set; }
    public long? PeriodReopenRequestId { get; private set; }
    public PeriodReopenRequest? PeriodReopenRequest { get; private set; }
    public long? AccountBalanceSnapshotId { get; private set; }
    public AccountBalanceSnapshot? AccountBalanceSnapshot { get; private set; }
    public long? AccountId { get; private set; }
    public Account? Account { get; private set; }
    public long? CostCenterId { get; private set; }
    public CostCenter? CostCenter { get; private set; }
    public long? PartyId { get; private set; }
    public Party? Party { get; private set; }
    public long? VoucherTypeId { get; private set; }
    public VoucherType? VoucherType { get; private set; }
    public long? OpeningBalanceId { get; private set; }
    public OpeningBalance? OpeningBalance { get; private set; }
    public long? FiscalYearClosingId { get; private set; }
    public FiscalYearClosing? FiscalYearClosing { get; private set; }

    private AuditTrailEntry()
    {
    }

    public static AuditTrailEntry ForJournalEntry(JournalEntry journalEntry, AuditOperation operation, long companyId, string actor, DateTimeOffset occurredAt, string? notes = null) =>
        Create(companyId, operation, actor, occurredAt, notes, journalEntry: journalEntry);

    public static AuditTrailEntry ForAccountingPeriod(AccountingPeriod accountingPeriod, AuditOperation operation, long companyId, string actor, DateTimeOffset occurredAt, string? notes = null) =>
        Create(companyId, operation, actor, occurredAt, notes, accountingPeriod: accountingPeriod);

    public static AuditTrailEntry ForPeriodReopenRequest(PeriodReopenRequest periodReopenRequest, AuditOperation operation, long companyId, string actor, DateTimeOffset occurredAt, string? notes = null) =>
        Create(companyId, operation, actor, occurredAt, notes, periodReopenRequest: periodReopenRequest);

    public static AuditTrailEntry ForAccountBalanceSnapshot(AccountBalanceSnapshot accountBalanceSnapshot, AuditOperation operation, long companyId, string actor, DateTimeOffset occurredAt, string? notes = null) =>
        Create(companyId, operation, actor, occurredAt, notes, accountBalanceSnapshot: accountBalanceSnapshot);

    public static AuditTrailEntry ForAccount(Account account, AuditOperation operation, long companyId, string actor, DateTimeOffset occurredAt, string? notes = null) =>
        Create(companyId, operation, actor, occurredAt, notes, account: account);

    public static AuditTrailEntry ForCostCenter(CostCenter costCenter, AuditOperation operation, long companyId, string actor, DateTimeOffset occurredAt, string? notes = null) =>
        Create(companyId, operation, actor, occurredAt, notes, costCenter: costCenter);

    public static AuditTrailEntry ForParty(Party party, AuditOperation operation, long companyId, string actor, DateTimeOffset occurredAt, string? notes = null) =>
        Create(companyId, operation, actor, occurredAt, notes, party: party);

    public static AuditTrailEntry ForVoucherType(VoucherType voucherType, AuditOperation operation, long companyId, string actor, DateTimeOffset occurredAt, string? notes = null) =>
        Create(companyId, operation, actor, occurredAt, notes, voucherType: voucherType);

    public static AuditTrailEntry ForOpeningBalance(OpeningBalance openingBalance, AuditOperation operation, long companyId, string actor, DateTimeOffset occurredAt, string? notes = null) =>
        Create(companyId, operation, actor, occurredAt, notes, openingBalance: openingBalance);

    public static AuditTrailEntry ForFiscalYearClosing(FiscalYearClosing fiscalYearClosing, AuditOperation operation, long companyId, string actor, DateTimeOffset occurredAt, string? notes = null) =>
        Create(companyId, operation, actor, occurredAt, notes, fiscalYearClosing: fiscalYearClosing);

    private static AuditTrailEntry Create(
        long companyId,
        AuditOperation operation,
        string actor,
        DateTimeOffset occurredAt,
        string? notes,
        JournalEntry? journalEntry = null,
        AccountingPeriod? accountingPeriod = null,
        PeriodReopenRequest? periodReopenRequest = null,
        AccountBalanceSnapshot? accountBalanceSnapshot = null,
        Account? account = null,
        CostCenter? costCenter = null,
        Party? party = null,
        VoucherType? voucherType = null,
        OpeningBalance? openingBalance = null,
        FiscalYearClosing? fiscalYearClosing = null)
    {
        if (string.IsNullOrWhiteSpace(actor))
            throw new ArgumentException("Actor is required.", nameof(actor));

        var referenceCount = new object?[]
            {
                journalEntry, accountingPeriod, periodReopenRequest, accountBalanceSnapshot,
                account, costCenter, party, voucherType, openingBalance, fiscalYearClosing
            }
            .Count(reference => reference is not null);
        if (referenceCount != 1)
            throw new ArgumentException("Exactly one audited entity reference must be set.");

        return new AuditTrailEntry
        {
            CompanyId = companyId,
            Operation = operation,
            Actor = actor,
            OccurredAt = occurredAt,
            Notes = notes,
            JournalEntry = journalEntry,
            AccountingPeriod = accountingPeriod,
            PeriodReopenRequest = periodReopenRequest,
            AccountBalanceSnapshot = accountBalanceSnapshot,
            Account = account,
            CostCenter = costCenter,
            Party = party,
            VoucherType = voucherType,
            OpeningBalance = openingBalance,
            FiscalYearClosing = fiscalYearClosing
        };
    }
}
