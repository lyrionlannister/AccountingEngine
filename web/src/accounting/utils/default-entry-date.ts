import type { AccountingPeriod } from '../types/period'

/** Hoy si cae dentro del período; si no, el primer día del período. */
export const defaultEntryDate = (period: AccountingPeriod | undefined, today: string): string => {
  if (!period) return today
  return today >= period.startDate && today <= period.endDate ? today : period.startDate
}

/** Fecha de hoy (`yyyy-MM-dd`) en la zona del usuario: con toISOString, de noche en México ya sería mañana. */
export const localToday = (): string => {
  const now = new Date()
  const pad = (n: number) => String(n).padStart(2, '0')
  return `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`
}
