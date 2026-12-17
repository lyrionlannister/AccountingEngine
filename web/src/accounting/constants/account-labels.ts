import type { Terminology } from '../../companies/types/terminology'
import type { AccountNature, AccountType } from '../types/account'

export const accountNatureLabels = (terms: Terminology): Record<AccountNature, string> => ({
  Debit: terms.debitNature,
  Credit: terms.creditNature,
})

export const accountTypeLabels = (terms: Terminology): Record<AccountType, string> => ({
  Asset: 'Activo',
  Liability: 'Pasivo',
  Equity: terms.equity,
  Revenue: 'Ingresos',
  Expense: 'Gastos',
})

/** Naturaleza habitual de cada tipo: activos y gastos son deudores; pasivo, capital e ingresos, acreedores. */
export const DEFAULT_NATURE_BY_TYPE: Record<AccountType, AccountNature> = {
  Asset: 'Debit',
  Liability: 'Credit',
  Equity: 'Credit',
  Revenue: 'Credit',
  Expense: 'Debit',
}
