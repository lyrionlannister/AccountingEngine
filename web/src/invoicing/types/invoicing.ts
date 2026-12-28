export type FiscalDocumentStatus = 'Draft' | 'Sent' | 'Accepted' | 'Rejected' | 'Cancelled'

export type FiscalReceiver = {
  /** Código DIAN del tipo de documento. */
  identificationType: string
  isLegalEntity: boolean
  email: string | null
  address: string | null
  municipalityCode: string | null
}

export type FiscalPayment = {
  isCredit: boolean
  /** Código DIAN del medio de pago. */
  methodCode: string
  dueDate: string | null
}

export type FiscalDocumentLine = {
  description: string
  productCode: string | null
  quantity: number
  unitPrice: number
  /** Fracción: 0.19 es 19 %. */
  taxRate: number
  taxCode: string
  subtotal: number
  taxAmount: number
}

export type FiscalDocument = {
  publicId: string
  currencyCode: string
  status: FiscalDocumentStatus
  receiverTaxId: string
  receiverName: string
  issuedAt: string
  subtotal: number
  taxTotal: number
  total: number
  providerError: string | null
  /** Número autorizado; lo asigna el servicio de facturación al validar. */
  officialNumber: string | null
  /** CUFE. */
  uniqueCode: string | null
  awaitingProvider: boolean
  cancellationPending: boolean
  cancellationReason: string | null
  receiver: FiscalReceiver | null
  payment: FiscalPayment | null
  lines: FiscalDocumentLine[]
}

export type InvoiceIssuer = {
  taxId: string
  legalName: string
  numberingRangeId: number | null
  creditNoteRangeId: number | null
  defaultTaxRate: number
  connectedAt: string
}

export type NumberingRange = {
  id: number
  prefix: string | null
  active: boolean
}

export type ConnectIssuerBody = {
  taxId: string
  legalName: string
  numberingRangeId: number | null
  creditNoteRangeId: number | null
  clientId: string
  clientSecret: string
  username: string
  password: string
  defaultTaxRate: number
}

export type CreateInvoiceBody = {
  /** 0: factura de venta. La nota crédito la genera la anulación. */
  type: 0
  idempotencyKey: string
  receiverTaxId: string
  receiverName: string
  lines: { description: string; productCode: string | null; quantity: number; unitPrice: number; taxRate: number }[]
  receiver: FiscalReceiver
  payment: FiscalPayment
}
