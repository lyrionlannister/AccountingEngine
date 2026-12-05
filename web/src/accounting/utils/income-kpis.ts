import type { TrialBalanceLine } from '../types/trial-balance'
import { toCents } from './formatters'

/**
 * KPIs del período desde la balanza (P-W3): ingresos = haber − debe de cuentas Revenue, gastos = debe − haber de
 * cuentas Expense, utilidad = ingresos − gastos. Solo movimientos del período, sin saldo inicial. En centavos.
 */
export const incomeKpis = (lines: TrialBalanceLine[]) => {
  const revenueCents = lines.filter((l) => l.type === 'Revenue').reduce((s, l) => s + toCents(l.creditTotal) - toCents(l.debitTotal), 0)
  const expenseCents = lines.filter((l) => l.type === 'Expense').reduce((s, l) => s + toCents(l.debitTotal) - toCents(l.creditTotal), 0)
  return { revenueCents, expenseCents, profitCents: revenueCents - expenseCents }
}
