import type { PagedResult } from '../../lib/types/paged-result'
import type { AccountNature, AccountType } from './account'

export type TrialBalanceLine = {
  accountPublicId: string
  accountCode: string
  accountName: string
  nature: AccountNature
  type: AccountType
  openingDebit: number
  openingCredit: number
  debitTotal: number
  creditTotal: number
  /** null si el saldo de la cuenta nunca se recalculó: sus movimientos aparecen en cero. */
  calculatedAt: string | null
}

export type TrialBalanceTotals = {
  openingDebit: number
  openingCredit: number
  debitTotal: number
  creditTotal: number
}

/** El sobre paginado más los totales del período completo (no de la página). */
export type TrialBalanceResult = PagedResult<TrialBalanceLine> & { totals: TrialBalanceTotals }
