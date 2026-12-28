import { useEffect, useState } from 'react'
import { Download } from 'lucide-react'
import { useParams } from 'react-router'
import { formatAmount, formatDate, formatDateTime, formatMoney } from '../../accounting/utils/formatters'
import { useAuth } from '../../auth/hooks/use-auth'
import { canPostEntries } from '../../companies/utils/role-permissions'
import { DataPanel } from '../../layout/components/data-panel'
import { PageTitle } from '../../layout/components/page-title'
import { QueryBoundary } from '../../layout/components/query-boundary'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import { useSubmit } from '../../lib/hooks/use-submit'
import { saveFile } from '../../lib/utils/save-file'
import { isUserActive } from '../../lib/utils/user-activity'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Table } from '../../ui/components/table'
import { CancelInvoiceDialog } from '../components/cancel-invoice-dialog'
import { EmitInvoiceDialog } from '../components/emit-invoice-dialog'
import { InvoiceFact } from '../components/invoice-fact'
import { InvoiceStatusBadge } from '../components/invoice-status-badge'
import { IDENTIFICATION_TYPES, PAYMENT_METHODS, PENDING_POLL_MS } from '../constants/invoicing-options'
import type { FiscalDocument } from '../types/invoicing'
import { taxLabel, toBasisPoints } from '../utils/invoice-draft'
import { canEmitInvoice, isInvoicePending } from '../utils/invoice-status'
import { downloadInvoice, refreshInvoice } from '../utils/invoicing-api'

/** Una factura: revisarla, emitirla, seguir su validación, descargarla y anularla. */
export const InvoiceDetailPage = () => {
  const { publicId = '' } = useParams()
  const { activeCompany } = useAuth()
  const { data, error, loading, reload } = useApiQuery<FiscalDocument>(`/invoicing/documents/${encodeURIComponent(publicId)}`)
  const action = useSubmit()
  // Lo último que respondió una acción sobre esta factura; hasta entonces, la lectura inicial.
  const [updated, setUpdated] = useState<FiscalDocument | null>(null)
  const [emitting, setEmitting] = useState(false)
  const [cancelling, setCancelling] = useState(false)
  const invoice = updated ?? data
  const companyPublicId = activeCompany?.companyPublicId
  const pending = invoice !== null && isInvoicePending(invoice)
  const canOperate = canPostEntries(activeCompany)

  useEffect(() => {
    if (!pending || !companyPublicId) return
    const timer = window.setInterval(() => {
      if (!isUserActive()) return
      // Un fallo suelto se reintenta en la siguiente vuelta; el botón de consultar sí muestra el error.
      refreshInvoice(companyPublicId, publicId).then(setUpdated).catch(() => undefined)
    }, PENDING_POLL_MS)
    return () => window.clearInterval(timer)
  }, [pending, companyPublicId, publicId])

  const refresh = async () => {
    if (!companyPublicId) return
    const result = await action.run(() => refreshInvoice(companyPublicId, publicId))
    if (result) setUpdated(result)
  }

  const download = async (format: 'pdf' | 'xml') => {
    if (!companyPublicId || !invoice) return
    const file = await action.run(() => downloadInvoice(companyPublicId, publicId, format))
    if (file) saveFile(file, `${invoice.officialNumber ?? 'factura'}.${format}`)
  }

  const finish = (result: FiscalDocument) => {
    setEmitting(false)
    setCancelling(false)
    setUpdated(result)
  }

  const downloadable = invoice?.status === 'Accepted' || invoice?.status === 'Cancelled'

  return (
    <div className="grid content-start gap-5">
      <PageTitle
        section="Facturación"
        title={invoice?.officialNumber ? `Factura ${invoice.officialNumber}` : 'Factura'}
        actions={
          invoice && (
            <>
              {downloadable && (
                <>
                  <Button disabled={action.submitting} onClick={() => void download('pdf')}>
                    <Download className="size-4" aria-hidden />
                    PDF
                  </Button>
                  <Button disabled={action.submitting} onClick={() => void download('xml')}>
                    <Download className="size-4" aria-hidden />
                    XML
                  </Button>
                </>
              )}
              {pending && (
                <Button loading={action.submitting} onClick={() => void refresh()}>
                  Consultar estado
                </Button>
              )}
              {canOperate && canEmitInvoice(invoice) && (
                <Button variant="primary" onClick={() => setEmitting(true)}>
                  {invoice.status === 'Draft' ? 'Emitir' : 'Reintentar emisión'}
                </Button>
              )}
              {canOperate && invoice.status === 'Accepted' && !invoice.cancellationPending && (
                <Button variant="danger-secondary" onClick={() => setCancelling(true)}>
                  Anular
                </Button>
              )}
            </>
          )
        }
      />
      {action.error && <Alert tone="error">{action.error}</Alert>}
      <QueryBoundary loading={loading && !invoice} error={invoice ? null : error} onRetry={reload}>
        {invoice && (
          <>
            {invoice.providerError && (
              <Alert tone="error" title={invoice.status === 'Accepted' ? 'No se pudo anular:' : 'La factura fue rechazada:'}>
                {invoice.providerError}
                {invoice.status === 'Rejected' && ' Si el error está en los datos, crea una factura nueva: esta no se puede editar.'}
              </Alert>
            )}
            {pending && <Alert tone="info">La DIAN está validando. Esta pantalla se actualiza sola; puedes salir y volver después.</Alert>}

            <section className="rounded-md border border-line bg-surface p-4.5 shadow-card">
              <dl className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
                <InvoiceFact label="Estado">
                  <span aria-live="polite">
                    <InvoiceStatusBadge invoice={invoice} />
                  </span>
                </InvoiceFact>
                <InvoiceFact label="Cliente">{invoice.receiverName}</InvoiceFact>
                <InvoiceFact label={IDENTIFICATION_TYPES.find((t) => t.code === invoice.receiver?.identificationType)?.label ?? 'Documento'}>
                  {invoice.receiverTaxId}
                </InvoiceFact>
                <InvoiceFact label="Fecha">{formatDateTime(invoice.issuedAt, 'CO')}</InvoiceFact>
                {invoice.payment && (
                  <InvoiceFact label="Pago">
                    {invoice.payment.isCredit ? 'Crédito' : 'Contado'} ·{' '}
                    {PAYMENT_METHODS.find((m) => m.code === invoice.payment?.methodCode)?.label ?? invoice.payment.methodCode}
                    {invoice.payment.dueDate && ` · vence ${formatDate(invoice.payment.dueDate, 'CO')}`}
                  </InvoiceFact>
                )}
                {invoice.receiver?.email && <InvoiceFact label="Correo">{invoice.receiver.email}</InvoiceFact>}
                {invoice.cancellationReason && <InvoiceFact label="Motivo de anulación">{invoice.cancellationReason}</InvoiceFact>}
                {invoice.uniqueCode && (
                  <div className="min-w-0 sm:col-span-2 lg:col-span-3">
                    <InvoiceFact label="CUFE">
                      <span className="font-mono text-[11.5px] break-all">{invoice.uniqueCode}</span>
                    </InvoiceFact>
                  </div>
                )}
              </dl>
            </section>

            <DataPanel
              footer={
                <div className="flex flex-wrap justify-end gap-x-6 gap-y-1 font-mono text-[12.5px] tabular-nums">
                  <span>Subtotal {formatAmount(invoice.subtotal, 'CO')}</span>
                  <span>IVA {formatAmount(invoice.taxTotal, 'CO')}</span>
                  <b>Total {formatMoney(invoice.total, invoice.currencyCode, 'CO')}</b>
                </div>
              }
            >
              <Table
                columns={[
                  { key: 'description', header: 'Descripción', render: (r) => <span className="whitespace-normal">{r.line.description}</span> },
                  { key: 'quantity', header: 'Cantidad', align: 'right', render: (r) => formatAmount(r.line.quantity, 'CO') },
                  { key: 'price', header: 'Precio', align: 'right', render: (r) => formatAmount(r.line.unitPrice, 'CO') },
                  { key: 'tax', header: 'IVA', align: 'right', render: (r) => taxLabel(toBasisPoints(r.line.taxRate)) },
                  { key: 'subtotal', header: 'Subtotal', align: 'right', render: (r) => formatAmount(r.line.subtotal, 'CO') },
                ]}
                rows={invoice.lines.map((line, index) => ({ line, index }))}
                rowKey={(r) => r.index}
                empty="Sin líneas."
              />
            </DataPanel>
          </>
        )}
      </QueryBoundary>
      {emitting && invoice && <EmitInvoiceDialog invoice={invoice} onClose={() => setEmitting(false)} onDone={finish} />}
      {cancelling && invoice && <CancelInvoiceDialog invoice={invoice} onClose={() => setCancelling(false)} onDone={finish} />}
    </div>
  )
}
