import type { MasterDataTab } from '../types/master-data'

/** Cómo se nombra un registro de cada maestro en títulos y botones. */
export const MASTER_DATA_SINGULAR: Record<MasterDataTab, { new: string; title: string }> = {
  'cost-centers': { new: 'Nuevo centro de costo', title: 'Alta de centro de costo' },
  parties: { new: 'Nuevo tercero', title: 'Alta de tercero' },
  'voucher-types': { new: 'Nuevo tipo de comprobante', title: 'Alta de tipo de comprobante' },
}
