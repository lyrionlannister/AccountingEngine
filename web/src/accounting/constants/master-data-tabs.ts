import type { Terminology } from '../../companies/types/terminology'
import type { Tab } from '../../ui/types/tabs'

export const masterDataTabs = (terms: Terminology): Tab[] => [
  { key: 'cost-centers', label: terms.costCenters },
  { key: 'parties', label: terms.thirdParties },
  { key: 'voucher-types', label: terms.voucherTypes },
]

export const NUMBERING_MODE_LABELS = {
  Automatic: 'Automática',
  Manual: 'Manual',
} as const
