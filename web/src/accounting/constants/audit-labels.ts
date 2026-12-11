import type { AuditOperation } from '../types/audit-trail'

export const AUDIT_OPERATION_LABELS: Record<AuditOperation, string> = {
  JournalEntryPosted: 'Póliza contabilizada',
  JournalEntryReversed: 'Póliza reversada',
  PeriodClosed: 'Período cerrado',
  PeriodReopenRequested: 'Reapertura solicitada',
  PeriodReopenResolved: 'Reapertura resuelta',
  AccountBalanceRecalculated: 'Saldo recalculado',
  AccountCreated: 'Cuenta creada',
  CostCenterCreated: 'Centro de costo creado',
  PartyCreated: 'Tercero creado',
  VoucherTypeCreated: 'Tipo de comprobante creado',
  AccountingPeriodCreated: 'Período creado',
  OpeningBalanceCreated: 'Apertura cargada',
  FiscalYearClosed: 'Ejercicio cerrado',
}

export const AUDIT_PAGE_SIZE = 50
