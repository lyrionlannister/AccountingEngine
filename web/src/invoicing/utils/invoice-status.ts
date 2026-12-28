import type { BadgeTone } from '../../ui/types/badge'
import type { FiscalDocument } from '../types/invoicing'

/** El proveedor todavía no resuelve la emisión o la anulación. */
export const isInvoicePending = (doc: Pick<FiscalDocument, 'awaitingProvider' | 'cancellationPending'>): boolean =>
  doc.awaitingProvider || doc.cancellationPending

/** Se puede enviar: es un borrador, la rechazaron o el envío anterior no llegó. */
export const canEmitInvoice = (doc: Pick<FiscalDocument, 'status' | 'awaitingProvider'>): boolean =>
  !doc.awaitingProvider && (doc.status === 'Draft' || doc.status === 'Rejected' || doc.status === 'Sent')

export const invoiceStatus = (doc: Pick<FiscalDocument, 'status' | 'awaitingProvider' | 'cancellationPending'>): { label: string; tone: BadgeTone } => {
  if (doc.cancellationPending) return { label: 'Anulación en validación', tone: 'warning' }
  if (doc.awaitingProvider) return { label: 'En validación', tone: 'warning' }
  switch (doc.status) {
    case 'Accepted':
      return { label: 'Aceptada', tone: 'success' }
    case 'Rejected':
      return { label: 'Rechazada', tone: 'error' }
    case 'Cancelled':
      return { label: 'Anulada', tone: 'neutral' }
    case 'Sent':
      return { label: 'Envío sin confirmar', tone: 'warning' }
    default:
      return { label: 'Borrador', tone: 'neutral' }
  }
}
