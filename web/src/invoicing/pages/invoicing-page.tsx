import { useState } from 'react'
import { PageTitle } from '../../layout/components/page-title'
import { DataPanel } from '../../layout/components/data-panel'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { useAuth } from '../../auth/hooks/use-auth'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import { postJson } from '../../lib/http'

type FiscalDocument = {
  publicId: string
  status: string
  series: string
  consecutive: number | null
  externalId: string | null
  receiverName: string
  receiverTaxId: string
  total: number
  currencyCode: string
  providerError: string | null
}

type Paged = { items: FiscalDocument[]; totalItems: number }

/** Facturación electrónica con terminología por país: MX factura/CFDI/UUID, CO factura electrónica/CUFE. */
export const InvoicingPage = () => {
  const { company } = useActiveCompany()
  const { accessToken, activeCompany } = useAuth()
  const [busy, setBusy] = useState<string | null>(null)
  const { data, error, loading, reload } = useApiQuery<Paged>('/invoicing/documents?page=1&pageSize=50')

  const isColombia = company?.countryCode === 'CO'
  const title = isColombia ? 'Facturación electrónica' : 'Facturas (CFDI)'
  const externalIdLabel = isColombia ? 'CUFE' : 'UUID'
  const consecutiveLabel = isColombia ? 'Consecutivo' : 'Folio'
  const cancelLabel = isColombia ? 'Anular (nota crédito)' : 'Cancelar CFDI'

  const act = async (doc: FiscalDocument, action: 'emit' | 'cancel') => {
    if (!accessToken || !activeCompany) return
    setBusy(doc.publicId)
    try {
      const path = `/companies/${activeCompany.companyPublicId}/invoicing/documents/${doc.publicId}/${action}`
      await postJson(path, action === 'cancel' ? { reason: 'Anulación solicitada por el usuario' } : undefined, accessToken)
      reload()
    } finally {
      setBusy(null)
    }
  }

  return (
    <div className="grid content-start gap-5">
      <PageTitle
        section="Facturación"
        title={title}
        description={isColombia
          ? 'Documentos electrónicos validados ante la DIAN, identificados por su CUFE.'
          : 'Comprobantes CFDI 4.0 timbrados por tu PAC, identificados por su UUID.'}
      />
      <DataPanel>
        {loading && <p>Cargando documentos…</p>}
        {error && <p role="alert">{error.message}</p>}
        {data && data.items.length === 0 && <p>Aún no hay documentos fiscales. Crea el primero desde el API o la integración.</p>}
        {data && data.items.length > 0 && (
          <table className="w-full text-left text-sm">
            <thead>
              <tr><th>{consecutiveLabel}</th><th>Receptor</th><th>Estado</th><th>{externalIdLabel}</th><th>Total</th><th /></tr>
            </thead>
            <tbody>
              {data.items.map((doc) => (
                <tr key={doc.publicId}>
                  <td>{doc.series}{doc.consecutive ?? '—'}</td>
                  <td>{doc.receiverName} ({doc.receiverTaxId})</td>
                  <td>{doc.status}{doc.providerError ? `: ${doc.providerError}` : ''}</td>
                  <td className="break-all">{doc.externalId ?? '—'}</td>
                  <td>{doc.total} {doc.currencyCode}</td>
                  <td>
                    {doc.status !== 'Accepted' && doc.status !== 'Cancelled' && (
                      <button type="button" disabled={busy === doc.publicId} onClick={() => act(doc, 'emit')}>Emitir</button>
                    )}
                    {doc.status === 'Accepted' && (
                      <button type="button" disabled={busy === doc.publicId} onClick={() => act(doc, 'cancel')}>{cancelLabel}</button>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </DataPanel>
    </div>
  )
}
