import type { ReactNode } from 'react'
import type { InvoiceDraftLine } from '../types/invoice-draft'
import type { FiscalDocument, InvoiceIssuer } from '../types/invoicing'

export type ConnectIssuerDialogProps = {
  /** Emisor actual, si se está reemplazando. */
  current: InvoiceIssuer | null
  onClose: () => void
  onConnected: () => void
}

export type NumberingRangesDialogProps = {
  onClose: () => void
}

export type InvoiceDialogProps = {
  invoice: FiscalDocument
  onClose: () => void
  onDone: (invoice: FiscalDocument) => void
}

export type InvoiceLineEditorProps = {
  index: number
  line: InvoiceDraftLine
  taxOptions: number[]
  canRemove: boolean
  onChange: (line: InvoiceDraftLine) => void
  onRemove: () => void
}

export type InvoiceFactProps = {
  label: string
  children: ReactNode
}

export type InvoiceStatusBadgeProps = {
  invoice: FiscalDocument
}

export type InvoicingAvailabilityProps = {
  children: ReactNode
}
