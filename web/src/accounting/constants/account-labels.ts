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
