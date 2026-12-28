import { useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { Plus } from 'lucide-react'
import { Link, useNavigate } from 'react-router'
import { formatCents } from '../../accounting/utils/formatters'
import { useAuth } from '../../auth/hooks/use-auth'
import { canPostEntries } from '../../companies/utils/role-permissions'
import { Card } from '../../layout/components/card'
import { DataPanel } from '../../layout/components/data-panel'
import { PageTitle } from '../../layout/components/page-title'
import { QueryBoundary } from '../../layout/components/query-boundary'
import { useSubmit } from '../../lib/hooks/use-submit'
import { newSubmissionKey } from '../../lib/utils/submission-key'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import { Select } from '../../ui/components/select'
import { InvoiceLineEditor } from '../components/invoice-line-editor'
import { InvoicingAvailability } from '../components/invoicing-availability'
import { IDENTIFICATION_TYPES, NIT_CODE, PAYMENT_METHODS } from '../constants/invoicing-options'
import { useInvoiceIssuer } from '../hooks/use-invoice-issuer'
import type { InvoiceDraft, InvoiceDraftLine } from '../types/invoice-draft'
import type { InvoiceIssuer } from '../types/invoicing'
import {
  emptyInvoiceDraft,
  invoiceLineError,
  invoiceTotals,
  isInvoiceDraftComplete,
  newInvoiceLine,
  taxOptions,
  toBasisPoints,
  toInvoiceBody,
} from '../utils/invoice-draft'
import { createInvoice } from '../utils/invoicing-api'

export const NewInvoicePage = () => {
  const { activeCompany } = useAuth()
  const { issuer, missing, error, loading, reload } = useInvoiceIssuer()

  return (
    <div className="grid content-start gap-5">
      <PageTitle section="Facturación" title="Nueva factura" description="Se guarda como borrador para revisarla antes de emitirla." />
      <InvoicingAvailability>
        {!canPostEntries(activeCompany) ? (
          <Alert tone="info">Tu rol permite consultar facturas, no crearlas.</Alert>
        ) : (
          <QueryBoundary loading={loading && !issuer} error={error} onRetry={reload}>
            {missing && (
              <Alert tone="warning">
                La empresa todavía no tiene un emisor conectado.{' '}
                <Link to="/facturacion" className="text-link underline">
                  Ir a facturación
                </Link>
              </Alert>
            )}
            {issuer && <InvoiceForm issuer={issuer} />}
          </QueryBoundary>
        )}
      </InvoicingAvailability>
    </div>
  )
}

const InvoiceForm = ({ issuer }: { issuer: InvoiceIssuer }) => {
  const { activeCompany } = useAuth()
  const navigate = useNavigate()
  const { submitting, error, run } = useSubmit()
  const defaultTax = toBasisPoints(issuer.defaultTaxRate)
  const [draft, setDraft] = useState<InvoiceDraft>(emptyInvoiceDraft)
  const [lines, setLines] = useState<InvoiceDraftLine[]>(() => [newInvoiceLine(1, defaultTax)])
  const [nextKey, setNextKey] = useState(2)
  // Reintentar lo mismo reutiliza la clave y no duplica; si se corrige algo, es otra factura.
  const submission = useRef({ content: '', key: '' })

  const totals = invoiceTotals(lines)
  const canSubmit = !submitting && isInvoiceDraftComplete(draft) && lines.every((l) => invoiceLineError(l) === null)

  const set = (changes: Partial<InvoiceDraft>) => setDraft((d) => ({ ...d, ...changes }))

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!activeCompany || !canSubmit) return
    const body = toInvoiceBody(draft, lines)
    const content = JSON.stringify(body)
    if (submission.current.content !== content) submission.current = { content, key: newSubmissionKey() }
    const created = await run(() => createInvoice(activeCompany.companyPublicId, { ...body, idempotencyKey: submission.current.key }))
    if (created) navigate(`/facturacion/${created.publicId}`, { replace: true })
  }

  return (
    <form className="grid gap-5" onSubmit={submit} noValidate>
      {error && <Alert tone="error">{error}</Alert>}

      <Card title="Cliente">
        <div className="grid gap-3.5 md:grid-cols-2">
          <Field id="receiver-id-type" label="Tipo de documento">
            <Select
              id="receiver-id-type"
              value={draft.identificationType}
              onChange={(e) => set({ identificationType: e.target.value, isLegalEntity: e.target.value === NIT_CODE })}
            >
              {IDENTIFICATION_TYPES.map((t) => (
                <option key={t.code} value={t.code}>
                  {t.label}
                </option>
              ))}
            </Select>
          </Field>
          <Field
            id="receiver-tax-id"
            label="Número de documento"
            help={draft.identificationType === NIT_CODE ? 'Sin puntos ni dígito de verificación.' : 'Sin puntos.'}
          >
            <Input id="receiver-tax-id" maxLength={30} value={draft.receiverTaxId} onChange={(e) => set({ receiverTaxId: e.target.value })} />
          </Field>
          <Field id="receiver-name" label="Nombre o razón social">
            <Input id="receiver-name" maxLength={200} value={draft.receiverName} onChange={(e) => set({ receiverName: e.target.value })} />
          </Field>
          <Field id="receiver-person" label="Tipo de persona">
            <Select id="receiver-person" value={draft.isLegalEntity ? 'legal' : 'natural'} onChange={(e) => set({ isLegalEntity: e.target.value === 'legal' })}>
              <option value="legal">Jurídica</option>
              <option value="natural">Natural</option>
            </Select>
          </Field>
          <Field id="receiver-email" label="Correo" optional help="Ahí recibe la factura.">
            <Input id="receiver-email" type="email" maxLength={300} value={draft.email} onChange={(e) => set({ email: e.target.value })} />
          </Field>
          <Field id="receiver-address" label="Dirección" optional>
            <Input id="receiver-address" maxLength={300} value={draft.address} onChange={(e) => set({ address: e.target.value })} />
          </Field>
          <Field id="receiver-municipality" label="Código de municipio" optional help="Código DANE de 5 dígitos: 11001 es Bogotá.">
            <Input
              id="receiver-municipality"
              inputMode="numeric"
              maxLength={5}
              value={draft.municipalityCode}
              onChange={(e) => set({ municipalityCode: e.target.value })}
            />
          </Field>
        </div>
      </Card>

      <Card title="Pago">
        <div className="grid gap-3.5 md:grid-cols-3">
          <Field id="payment-form" label="Forma de pago">
            <Select id="payment-form" value={draft.isCredit ? 'credit' : 'cash'} onChange={(e) => set({ isCredit: e.target.value === 'credit' })}>
              <option value="cash">Contado</option>
              <option value="credit">Crédito</option>
            </Select>
          </Field>
          <Field id="payment-method" label="Medio de pago">
            <Select id="payment-method" value={draft.methodCode} onChange={(e) => set({ methodCode: e.target.value })}>
              {PAYMENT_METHODS.map((m) => (
                <option key={m.code} value={m.code}>
                  {m.label}
                </option>
              ))}
            </Select>
          </Field>
          {draft.isCredit && (
            <Field id="payment-due" label="Vencimiento">
              <Input id="payment-due" type="date" value={draft.dueDate} onChange={(e) => set({ dueDate: e.target.value })} />
            </Field>
          )}
        </div>
      </Card>

      <DataPanel
        footer={
          <div className="flex flex-wrap items-center justify-between gap-3">
            <Button
              onClick={() => {
                setLines((all) => [...all, newInvoiceLine(nextKey, defaultTax)])
                setNextKey((k) => k + 1)
              }}
            >
              <Plus className="size-3.5" aria-hidden />
              Agregar línea
            </Button>
            <div className="flex flex-wrap items-center gap-4 font-mono text-[12.5px] tabular-nums">
              <span>Subtotal {formatCents(totals.subtotalCents, 'CO')}</span>
              <span>IVA {formatCents(totals.taxCents, 'CO')}</span>
              <b>Total {formatCents(totals.totalCents, 'CO')}</b>
              <Button type="submit" variant="primary" loading={submitting} disabled={!canSubmit}>
                Guardar borrador
              </Button>
            </div>
          </div>
        }
      >
        {lines.map((line, index) => (
          <InvoiceLineEditor
            key={line.key}
            index={index}
            line={line}
            taxOptions={taxOptions(defaultTax)}
            canRemove={lines.length > 1}
            onChange={(updated) => setLines((all) => all.map((l) => (l.key === updated.key ? updated : l)))}
            onRemove={() => setLines((all) => all.filter((l) => l.key !== line.key))}
          />
        ))}
      </DataPanel>
    </form>
  )
}
