import type { FiscalYearClosing } from '../types/fiscal-year-closing'
import type { AccountingPeriod } from '../types/period'

/** Años que todavía se pueden cerrar: los que tienen algún período abierto y no tienen cierre, de menor a mayor. */
export const closableYears = (periods: AccountingPeriod[], closings: FiscalYearClosing[]): number[] => {
  const closed = new Set(closings.map((c) => c.year))
  const years = periods.filter((p) => p.status === 'Open').map((p) => Number(p.endDate.slice(0, 4)))
  return [...new Set(years)].filter((y) => !closed.has(y)).sort((a, b) => a - b)
}
