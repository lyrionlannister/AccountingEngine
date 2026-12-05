import type { Tab } from '../../ui/types/tabs'

export const MASTER_DATA_TABS: Tab[] = [
  { key: 'cost-centers', label: 'Centros de costo' },
  { key: 'parties', label: 'Terceros' },
  { key: 'voucher-types', label: 'Tipos de comprobante' },
]

export const NUMBERING_MODE_LABELS = {
  Automatic: 'Automática',
  Manual: 'Manual',
} as const
