import type { AccountingPeriod } from '../types/period'

const MONTHS = ['Enero', 'Febrero', 'Marzo', 'Abril', 'Mayo', 'Junio', 'Julio', 'Agosto', 'Septiembre', 'Octubre', 'Noviembre', 'Diciembre']

const pad = (n: number) => String(n).padStart(2, '0')

/** Mes calendario que contiene `isoDate` (yyyy-MM-dd): nombre ("Enero 2027"), primer y último día. */
export const monthPeriod = (isoDate: string): { name: string; startDate: string; endDate: string } => {
  const [year, month] = isoDate.split('-').map(Number)
  const lastDay = new Date(Date.UTC(year, month, 0)).getUTCDate()
  return { name: `${MONTHS[month - 1]} ${year}`, startDate: `${year}-${pad(month)}-01`, endDate: `${year}-${pad(month)}-${pad(lastDay)}` }
}

/** Sugerencia para el siguiente período: el mes que sigue al último registrado, o el mes de `today` si no hay ninguno. */
export const suggestNextPeriod = (periods: AccountingPeriod[], today: string) => {
  if (periods.length === 0) return monthPeriod(today)
  const lastEnd = periods.map((p) => p.endDate).sort().at(-1)!
  const [year, month, day] = lastEnd.split('-').map(Number)
  const next = new Date(Date.UTC(year, month - 1, day + 1))
  return monthPeriod(`${next.getUTCFullYear()}-${pad(next.getUTCMonth() + 1)}-${pad(next.getUTCDate())}`)
}

/** Primer período que se cruza con el rango, para avisar antes de enviar (el API también lo rechaza). */
export const overlappingPeriod = (periods: AccountingPeriod[], startDate: string, endDate: string): AccountingPeriod | undefined =>
  periods.find((p) => startDate <= p.endDate && endDate >= p.startDate)
