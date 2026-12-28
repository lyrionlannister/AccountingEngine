/** Línea en captura: cantidad y precio son texto hasta que se envía. */
export type InvoiceDraftLine = {
  key: number
  description: string
  productCode: string
  quantity: string
  unitPrice: string
  /** Porcentaje de IVA en centésimas de punto: 1900 es 19 %. */
  taxBasisPoints: number
}

export type InvoiceTotals = {
  subtotalCents: number
  taxCents: number
  totalCents: number
}

export type InvoiceDraft = {
  identificationType: string
  receiverTaxId: string
  receiverName: string
  isLegalEntity: boolean
  email: string
  address: string
  municipalityCode: string
  isCredit: boolean
  methodCode: string
  dueDate: string
}
