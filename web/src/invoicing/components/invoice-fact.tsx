import type { InvoiceFactProps } from '../props/invoicing-props'

/** Un dato de la factura dentro de una lista `dl`. */
export const InvoiceFact = ({ label, children }: InvoiceFactProps) => (
  <div className="min-w-0">
    <dt className="text-[11.5px] text-muted">{label}</dt>
    <dd className="text-sm break-words text-text">{children}</dd>
  </div>
)
