import type { FiscalDocumentStatus } from '../../invoicing/types/invoicing'
import type { AccountType } from './account'
import type { JournalEntryStatus } from './journal-entry'

/** Comprobante que coincide con la búsqueda global; link es la ruta interna de su detalle. */
export type GlobalSearchJournalEntry = {
  publicId: string
  voucherTypeCode: string
  sequenceNumber: number | null
  entryDate: string
  status: JournalEntryStatus
  description: string
  sourceReference: string | null
  link: string
}

/**
 * Cuenta del plan (PUC en Colombia) que coincide con la búsqueda global. Si admite movimientos, link lleva
 * a su libro mayor; si es de agrupación, al plan filtrado por su código.
 */
export type GlobalSearchAccount = {
  publicId: string
  code: string
  name: string
  type: AccountType
  allowsPosting: boolean
  isActive: boolean
  link: string
}

/** Tercero que coincide con la búsqueda global; link lleva a Maestros, pestaña de terceros. */
export type GlobalSearchParty = {
  publicId: string
  code: string
  name: string
  isActive: boolean
  link: string
}

/** Factura electrónica que coincide con la búsqueda global; el número oficial llega al validarse. */
export type GlobalSearchInvoice = {
  publicId: string
  officialNumber: string | null
  series: string
  consecutive: number | null
  type: 'Invoice' | 'CreditNote' | 'DebitNote'
  status: FiscalDocumentStatus
  receiverName: string
  receiverTaxId: string
  issuedAt: string
  link: string
}

/** Respuesta de GET /search: coincidencias agrupadas por tipo, cada grupo acotado a `limit` filas. */
export type GlobalSearchResult = {
  query: string
  limit: number
  journalEntries: GlobalSearchJournalEntry[]
  accounts: GlobalSearchAccount[]
  parties: GlobalSearchParty[]
  invoices: GlobalSearchInvoice[]
}

/** Fila ya aplanada para pintar y recorrer con teclado, sin importar de qué grupo salió. */
export type GlobalSearchItem = {
  /** Clave estable dentro del modal: grupo + publicId. */
  key: string
  group: string
  title: string
  detail: string
  link: string
}
