import type { Terminology } from '../../companies/types/terminology'
import type { MasterDataTab } from '../types/master-data'

/** Cómo se nombra un registro de cada maestro en títulos y botones. */
export const masterDataSingular = (terms: Terminology): Record<MasterDataTab, { new: string; title: string }> => ({
  'cost-centers': { new: `Nuevo ${terms.costCenter.toLowerCase()}`, title: `Alta de ${terms.costCenter.toLowerCase()}` },
  parties: { new: `Nuevo ${terms.thirdParty.toLowerCase()}`, title: `Alta de ${terms.thirdParty.toLowerCase()}` },
  'voucher-types': { new: terms.newVoucherType, title: terms.newVoucherTypeTitle },
})
