import type { Terminology } from '../../companies/types/terminology'
import type { AuditOperation } from '../types/audit-trail'

export const auditOperationLabels = (terms: Terminology): Record<AuditOperation, string> => ({
  JournalEntryPosted: terms.entryPosted,
  JournalEntryReversed: terms.entryReversed,
  JournalEntryDraftCreated: 'Borrador guardado',
  JournalEntryDraftUpdated: 'Borrador editado',
  JournalEntryDraftVoided: 'Borrador descartado',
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
  AccountUpdated: 'Cuenta editada',
  AccountDeactivated: 'Cuenta desactivada',
  AccountActivated: 'Cuenta reactivada',
  CostCenterUpdated: `${terms.costCenter} editado`,
  CostCenterDeactivated: `${terms.costCenter} desactivado`,
  CostCenterActivated: `${terms.costCenter} reactivado`,
  PartyUpdated: `${terms.thirdParty} editado`,
  PartyDeactivated: `${terms.thirdParty} desactivado`,
  PartyActivated: `${terms.thirdParty} reactivado`,
  VoucherTypeUpdated: 'Tipo de comprobante editado',
  VoucherTypeDeactivated: 'Tipo de comprobante desactivado',
  VoucherTypeActivated: 'Tipo de comprobante reactivado',
})

export const AUDIT_PAGE_SIZE = 50
