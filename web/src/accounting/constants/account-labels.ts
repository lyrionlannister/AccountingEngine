import type { AccountNature, AccountType } from '../types/account'

export const ACCOUNT_NATURE_LABELS: Record<AccountNature, string> = {
  Debit: 'Deudora',
  Credit: 'Acreedora',
}

export const ACCOUNT_TYPE_LABELS: Record<AccountType, string> = {
  Asset: 'Activo',
  Liability: 'Pasivo',
  Equity: 'Capital',
  Revenue: 'Ingresos',
  Expense: 'Gastos',
}

/** Naturaleza habitual de cada tipo: activos y gastos son deudores; pasivo, capital e ingresos, acreedores. */
export const DEFAULT_NATURE_BY_TYPE: Record<AccountType, AccountNature> = {
  Asset: 'Debit',
  Liability: 'Credit',
  Equity: 'Credit',
  Revenue: 'Credit',
  Expense: 'Debit',
}
