import { Badge } from '../../ui/components/badge'
import type { InvoiceStatusBadgeProps } from '../props/invoicing-props'
import { invoiceStatus } from '../utils/invoice-status'

export const InvoiceStatusBadge = ({ invoice }: InvoiceStatusBadgeProps) => {
  const { label, tone } = invoiceStatus(invoice)
  return <Badge tone={tone}>{label}</Badge>
}
