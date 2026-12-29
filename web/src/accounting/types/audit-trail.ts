export type AuditOperation =
  | 'JournalEntryPosted'
  | 'JournalEntryReversed'
  | 'JournalEntryDraftCreated'
  | 'JournalEntryDraftUpdated'
  | 'JournalEntryDraftVoided'
  | 'PeriodClosed'
  | 'PeriodReopenRequested'
  | 'PeriodReopenResolved'
  | 'AccountBalanceRecalculated'
  | 'AccountCreated'
  | 'CostCenterCreated'
  | 'PartyCreated'
  | 'VoucherTypeCreated'
  | 'AccountingPeriodCreated'
  | 'OpeningBalanceCreated'
  | 'FiscalYearClosed'
  | 'AccountUpdated'
  | 'AccountDeactivated'
  | 'AccountActivated'
  | 'CostCenterUpdated'
  | 'CostCenterDeactivated'
  | 'CostCenterActivated'
  | 'PartyUpdated'
  | 'PartyDeactivated'
  | 'PartyActivated'
  | 'VoucherTypeUpdated'
  | 'VoucherTypeDeactivated'
  | 'VoucherTypeActivated'

export type AuditTrailEntry = {
  publicId: string
  operation: AuditOperation
  actor: string
  occurredAt: string
  notes: string | null
  journalEntryPublicId: string | null
  accountingPeriodPublicId: string | null
  periodReopenRequestPublicId: string | null
  accountPublicId: string | null
  costCenterPublicId: string | null
  partyPublicId: string | null
  voucherTypePublicId: string | null
  fiscalYearClosingPublicId: string | null
}

/** Solicitud de reapertura todavía sin resolver, reconstruida desde la auditoría. */
export type PendingReopenRequest = {
  publicId: string
  requestedBy: string
  requestedAt: string
  accountingPeriodPublicId: string | null
  reason: string | null
}

export type PeriodReopenRequestResult = {
  publicId: string
  status: 'Pending' | 'Approved' | 'Rejected'
  requestedBy: string
  requestedAt: string
  resolvedBy: string | null
  resolvedAt: string | null
  resolutionNotes: string | null
}
