import { parseAmount } from '../../accounting/utils/parse-amount'
import { TAX_BASIS_POINTS } from '../constants/invoicing-options'
import type { InvoiceDraft, InvoiceDraftLine, InvoiceTotals } from '../types/invoice-draft'
import type { CreateInvoiceBody } from '../types/invoicing'

const COUNTRY = 'CO'

export const newInvoiceLine = (key: number, taxBasisPoints: number): InvoiceDraftLine => ({
  key,
  description: '',
  productCode: '',
  quantity: '1',
  unitPrice: '',
  taxBasisPoints,
})

export const emptyInvoiceDraft = (): InvoiceDraft => ({
  identificationType: '31',
  receiverTaxId: '',
  receiverName: '',
  isLegalEntity: true,
  email: '',
  address: '',
  municipalityCode: '',
  isCredit: false,
  methodCode: '10',
  dueDate: '',
})

/** Fracción del API (0.19) a centésimas de punto (1900). */
export const toBasisPoints = (rate: number): number => Math.round(rate * 10_000)

/** "19 %", "5 %", "2,5 %". */
export const taxLabel = (basisPoints: number): string => `${String(basisPoints / 100).replace('.', ',')} %`

/** Tarifas que se ofrecen: las usuales y la propia de la empresa, si es otra. */
export const taxOptions = (defaultBasisPoints: number): number[] => [...new Set([defaultBasisPoints, ...TAX_BASIS_POINTS])].sort((a, b) => b - a)

/** División entera con redondeo al más cercano y la mitad hacia arriba, igual que el API. Solo no negativos. */
const divideRounded = (numerator: bigint, denominator: bigint): bigint => (numerator + denominator / 2n) / denominator

/**
 * Importes de una línea en centavos, con enteros de principio a fin: el producto de cantidad y precio puede pasar de lo
 * que un `number` representa con exactitud.
 */
export const invoiceLineAmounts = (line: InvoiceDraftLine): { subtotalCents: number; taxCents: number } => {
  const quantity = BigInt(parseAmount(line.quantity, COUNTRY).cents)
  const price = BigInt(parseAmount(line.unitPrice, COUNTRY).cents)
  const subtotal = divideRounded(quantity * price, 100n)
  return { subtotalCents: Number(subtotal), taxCents: Number(divideRounded(subtotal * BigInt(line.taxBasisPoints), 10_000n)) }
}

export const invoiceTotals = (lines: InvoiceDraftLine[]): InvoiceTotals => {
  const amounts = lines.map(invoiceLineAmounts)
  const subtotalCents = amounts.reduce((sum, a) => sum + a.subtotalCents, 0)
  const taxCents = amounts.reduce((sum, a) => sum + a.taxCents, 0)
  return { subtotalCents, taxCents, totalCents: subtotalCents + taxCents }
}

/** Por qué una línea no se puede facturar, o null. */
export const invoiceLineError = (line: InvoiceDraftLine): string | null => {
  const quantity = parseAmount(line.quantity, COUNTRY)
  if (quantity.error) return `Cantidad: ${quantity.error}`
  const price = parseAmount(line.unitPrice, COUNTRY)
  if (price.error) return `Precio: ${price.error}`
  if (!line.description.trim()) return 'Escribe la descripción.'
  if (quantity.cents === 0) return 'La cantidad debe ser mayor que cero.'
  if (price.cents === 0) return 'El precio debe ser mayor que cero.'
  return null
}

export const isInvoiceDraftComplete = (draft: InvoiceDraft): boolean =>
  Boolean(draft.receiverTaxId.trim() && draft.receiverName.trim()) && (!draft.isCredit || Boolean(draft.dueDate))

export const toInvoiceBody = (draft: InvoiceDraft, lines: InvoiceDraftLine[]): Omit<CreateInvoiceBody, 'idempotencyKey'> => ({
  type: 0,
  receiverTaxId: draft.receiverTaxId.trim(),
  receiverName: draft.receiverName.trim(),
  lines: lines.map((line) => ({
    description: line.description.trim(),
    productCode: line.productCode.trim() || null,
    quantity: parseAmount(line.quantity, COUNTRY).cents / 100,
    unitPrice: parseAmount(line.unitPrice, COUNTRY).cents / 100,
    taxRate: line.taxBasisPoints / 10_000,
  })),
  receiver: {
    identificationType: draft.identificationType,
    isLegalEntity: draft.isLegalEntity,
    email: draft.email.trim() || null,
    address: draft.address.trim() || null,
    municipalityCode: draft.municipalityCode.trim() || null,
  },
  payment: { isCredit: draft.isCredit, methodCode: draft.methodCode, dueDate: draft.isCredit ? draft.dueDate : null },
})
