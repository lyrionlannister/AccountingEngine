/** Fila común de los maestros simples: centro de costo, tercero y tipo de comprobante. */
export type MasterDataRow = {
  publicId: string
  code: string
  name: string
  isActive: boolean
  numberingMode?: 'Automatic' | 'Manual'
}

export type MasterDataTab = 'cost-centers' | 'parties' | 'voucher-types'
