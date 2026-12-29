import type { AccountNature } from './account'

/** Movimiento del libro mayor: línea contabilizada con su comprobante y el saldo acumulado tras ella. */
export type AccountLedgerMovement = {
  journalEntryPublicId: string
  lineNumber: number
  entryDate: string
  sequenceNumber: number | null
  voucherTypeCode: string
  partyPublicId: string | null
  partyCode: string | null
  partyName: string | null
  description: string
  debit: number
  credit: number
  /** Saldo neto acumulado (débito − crédito) desde el saldo inicial del rango, aunque se pagine. */
  runningBalance: number
}

/** Totales del rango completo (no de la página); saldos netos con signo, en la moneda base. */
export type AccountLedgerTotals = {
  openingBalance: number
  debitTotal: number
  creditTotal: number
  closingBalance: number
  currencyCode: string
}

export type AccountLedgerResult = {
  accountPublicId: string
  accountCode: string
  accountName: string
  nature: AccountNature
  from: string | null
  to: string | null
  items: AccountLedgerMovement[]
  page: number
  pageSize: number
  totalItems: number
  totalPages: number
  totals: AccountLedgerTotals
}
