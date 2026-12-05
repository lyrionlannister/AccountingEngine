import type { BadgeTone } from '../../ui/types/badge'
import type { PeriodStatus } from '../types/period'

export const PERIOD_STATUS_LABELS: Record<PeriodStatus, string> = {
  Open: 'Abierto',
  Closed: 'Cerrado',
}

export const PERIOD_STATUS_TONES: Record<PeriodStatus, BadgeTone> = {
  Open: 'success',
  Closed: 'neutral',
}

/** Máximo del contrato de paginación (D-02): alcanza para más de 8 años de períodos mensuales. */
export const PERIODS_PAGE_SIZE = 100
