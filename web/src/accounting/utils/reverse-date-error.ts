import { DEFAULT_TERMINOLOGY } from '../../companies/constants/terminology'
import type { Terminology } from '../../companies/types/terminology'
import type { AccountingPeriod } from '../types/period'
import { formatDate } from './formatters'

const ISO_DATE = /^\d{4}-\d{2}-\d{2}$/

const isRealDate = (iso: string): boolean => {
  if (!ISO_DATE.test(iso)) return false
  const [year, month, day] = iso.split('-').map(Number)
  const date = new Date(Date.UTC(year, month - 1, day))
  return date.getUTCFullYear() === year && date.getUTCMonth() === month - 1 && date.getUTCDate() === day
}

/**
 * Por qué no sirve la fecha de una reversa, o null. La reversa va en el período de la póliza original, así que la
 * fecha debe caer dentro de él y el período debe seguir abierto (las mismas reglas que aplica el API).
 */
export const reverseDateError = (entryDate: string, period: AccountingPeriod | undefined, terms: Terminology = DEFAULT_TERMINOLOGY): string | null => {
  if (!entryDate) return `Indica la fecha de la ${terms.reversalNoun.toLowerCase()}.`
  if (!isRealDate(entryDate)) return 'La fecha no es válida.'
  if (!period) return null
  if (period.status !== 'Open') return `El período ${period.name} está cerrado: reábrelo para poder reversar.`
  if (entryDate < period.startDate || entryDate > period.endDate) {
    return `La fecha debe caer dentro de ${period.name} (${formatDate(period.startDate)} al ${formatDate(period.endDate)}).`
  }
  return null
}
