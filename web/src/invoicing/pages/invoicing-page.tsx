import { useState } from 'react'
import { Plus } from 'lucide-react'
import { Link, useNavigate } from 'react-router'
import { formatDateTime, formatMoney } from '../../accounting/utils/formatters'
import { useAuth } from '../../auth/hooks/use-auth'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { canPostEntries, isAdmin } from '../../companies/utils/role-permissions'
import { DataPanel } from '../../layout/components/data-panel'
import { PageTitle } from '../../layout/components/page-title'
import { QueryBoundary } from '../../layout/components/query-boundary'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import { useQueryParams } from '../../lib/hooks/use-query-params'
import type { PagedResult } from '../../lib/types/paged-result'
import { buildPath } from '../../lib/utils/build-path'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Pagination } from '../../ui/components/pagination'
import { Table } from '../../ui/components/table'
import { ConnectIssuerDialog } from '../components/connect-issuer-dialog'
import { InvoiceStatusBadge } from '../components/invoice-status-badge'
import { InvoicingAvailability } from '../components/invoicing-availability'
import { NumberingRangesDialog } from '../components/numbering-ranges-dialog'
import { INVOICES_PAGE_SIZE } from '../constants/invoicing-options'
import { useInvoiceIssuer } from '../hooks/use-invoice-issuer'
import type { FiscalDocument } from '../types/invoicing'

/** Facturas electrónicas de la empresa y el emisor con el que se validan. */
export const InvoicingPage = () => {
  const { activeCompany } = useAuth()
  const { company } = useActiveCompany()
  const navigate = useNavigate()
  const { page, setPage } = useQueryParams()
  const issuer = useInvoiceIssuer()
  const invoices = useApiQuery<PagedResult<FiscalDocument>>(
    company?.countryCode === 'CO' ? buildPath('/invoicing/documents', { page, pageSize: INVOICES_PAGE_SIZE }) : null,
  )
  const [connecting, setConnecting] = useState(false)
  const [showingRanges, setShowingRanges] = useState(false)
  const [message, setMessage] = useState<string | null>(null)
  const admin = isAdmin(activeCompany)

  return (
    <div className="grid content-start gap-5">
      <PageTitle
        section="Operación"
        title="Facturación electrónica"
        description="Facturas de venta validadas por la DIAN."
        actions={
          issuer.issuer &&
          canPostEntries(activeCompany) && (
            <Button variant="primary" onClick={() => navigate('/facturacion/nueva')}>
              <Plus className="size-4" aria-hidden />
              Nueva factura
            </Button>
          )
        }
      />
      <InvoicingAvailability>
        <div role="status" className="empty:-mb-5">{message && <Alert tone="success">{message}</Alert>}</div>
        <QueryBoundary loading={issuer.loading && !issuer.issuer} error={issuer.error} onRetry={issuer.reload}>
          {issuer.missing && (
            <Alert
              tone="warning"
              action={
                admin && (
                  <Button size="sm" variant="primary" onClick={() => setConnecting(true)}>
                    Conectar emisor
                  </Button>
                )
              }
            >
              {admin
                ? 'Para facturar, conecta primero la cuenta de facturación electrónica de la empresa.'
                : 'La empresa todavía no puede facturar: un administrador debe conectar su cuenta de facturación electrónica.'}
            </Alert>
          )}
          {issuer.issuer && (
            <section
              aria-label="Emisor"
              className="flex flex-wrap items-center justify-between gap-3 rounded-md border border-line bg-surface px-4.5 py-3 shadow-card"
            >
              <p className="text-sm">
                Emite <b>{issuer.issuer.legalName}</b> · NIT {issuer.issuer.taxId}
              </p>
              {admin && (
                <div className="flex flex-wrap gap-2">
                  <Button size="sm" onClick={() => setShowingRanges(true)}>
                    Ver rangos
                  </Button>
                  <Button size="sm" onClick={() => setConnecting(true)}>
                    Cambiar emisor
                  </Button>
                </div>
              )}
            </section>
          )}
        </QueryBoundary>

        <DataPanel
          footer={
            invoices.data && invoices.data.totalPages > 1 ? (
              <Pagination
                page={invoices.data.page}
                pageCount={invoices.data.totalPages}
                totalLabel={`${invoices.data.totalItems} facturas`}
                onChange={setPage}
              />
            ) : undefined
          }
        >
          <QueryBoundary loading={invoices.loading && !invoices.data} error={invoices.error} onRetry={invoices.reload}>
            <Table
              columns={[
                {
                  key: 'number',
                  header: 'Número',
                  render: (d) => (
                    <Link to={`/facturacion/${d.publicId}`} className="inline-flex min-h-11 items-center text-link hover:underline md:min-h-0">
                      {d.officialNumber ?? 'Sin número'}
                    </Link>
                  ),
                },
                { key: 'date', header: 'Fecha', render: (d) => formatDateTime(d.issuedAt, 'CO') },
                { key: 'receiver', header: 'Cliente', render: (d) => `${d.receiverName} · ${d.receiverTaxId}` },
                { key: 'status', header: 'Estado', render: (d) => <InvoiceStatusBadge invoice={d} /> },
                { key: 'total', header: 'Total', align: 'right', render: (d) => <span className="tabular-nums">{formatMoney(d.total, d.currencyCode, 'CO')}</span> },
              ]}
              rows={invoices.data?.items ?? []}
              rowKey={(d) => d.publicId}
              empty="Aún no hay facturas."
            />
          </QueryBoundary>
        </DataPanel>
      </InvoicingAvailability>

      {connecting && (
        <ConnectIssuerDialog
          current={issuer.issuer}
          onClose={() => setConnecting(false)}
          onConnected={() => {
            setConnecting(false)
            setMessage('Emisor conectado. Ya puedes facturar.')
            issuer.reload()
          }}
        />
      )}
      {showingRanges && <NumberingRangesDialog onClose={() => setShowingRanges(false)} />}
    </div>
  )
}
