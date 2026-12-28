import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import type { InvoiceIssuer } from '../types/invoicing'

/** Emisor conectado de la empresa. Que aún no haya uno (404) no es un error: `missing`. */
export const useInvoiceIssuer = () => {
  const { company } = useActiveCompany()
  const { data, error, loading, reload } = useApiQuery<InvoiceIssuer>(company?.countryCode === 'CO' ? '/invoicing/issuer' : null)
  const missing = error?.status === 404
  return { issuer: data, missing, error: missing ? null : error, loading, reload }
}
