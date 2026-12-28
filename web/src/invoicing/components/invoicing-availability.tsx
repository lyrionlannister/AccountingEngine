import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { Alert } from '../../ui/components/alert'
import type { InvoicingAvailabilityProps } from '../props/invoicing-props'

/** Muestra las pantallas de facturación solo en los países donde ya se puede emitir. */
export const InvoicingAvailability = ({ children }: InvoicingAvailabilityProps) => {
  const { company } = useActiveCompany()
  if (!company) {
    return (
      <p role="status" className="py-8 text-center text-[12.5px] text-muted">
        Cargando…
      </p>
    )
  }
  if (company.countryCode !== 'CO')
    return <Alert tone="info">La facturación electrónica todavía no está disponible para empresas de tu país. Tu contabilidad funciona igual.</Alert>
  return <>{children}</>
}
