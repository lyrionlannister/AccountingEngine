import type { Terminology } from '../../companies/types/terminology'
import type { AuditOperation } from '../types/audit-trail'

export const auditOperationLabels = (terms: Terminology): Record<AuditOperation, string> => ({
  JournalEntryPosted: terms.entryPosted,
  JournalEntryReversed: terms.entryReversed,
  PeriodClosed: 'Período cerrado',
  PeriodReopenRequested: 'Reapertura solicitada',
  PeriodReopenResolved: 'Reapertura resuelta',
  AccountBalanceRecalculated: 'Saldo recalculado',
  AccountCreated: 'Cuenta creada',
  CostCenterCreated: `${terms.costCenter} creado`,
  PartyCreated: `${terms.thirdParty} creado`,
  VoucherTypeCreated: terms.voucherTypeCreated,
  AccountingPeriodCreated: 'Período creado',
  OpeningBalanceCreated: terms.openingLoaded,
  FiscalYearClosed: 'Ejercicio cerrado',
})

export const AUDIT_PAGE_SIZE = 50
