import type { AccountingPeriod } from '../types/period'

/** El API ordena por fecha de inicio: el período por defecto es el abierto más reciente o, si no hay, el último. */
export const defaultPeriod = (periods: AccountingPeriod[]): AccountingPeriod | null =>
  periods.findLast((p) => p.status === 'Open') ?? periods.at(-1) ?? null
