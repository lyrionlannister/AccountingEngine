import { useState } from 'react'
import type { FormEvent } from 'react'
import { useAuth } from '../../auth/hooks/use-auth'
import { useSubmit } from '../../lib/hooks/use-submit'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Dialog } from '../../ui/components/dialog'
import { Field } from '../../ui/components/field'
import { Textarea } from '../../ui/components/textarea'
import { CANCEL_REASON_MAX_LENGTH } from '../constants/invoicing-options'
import type { InvoiceDialogProps } from '../props/invoicing-props'
import { cancelInvoice } from '../utils/invoicing-api'

export const CancelInvoiceDialog = ({ invoice, onClose, onDone }: InvoiceDialogProps) => {
  const { activeCompany } = useAuth()
  const { submitting, error, run } = useSubmit()
  const [reason, setReason] = useState('')

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!activeCompany || !reason.trim() || submitting) return
    const updated = await run(() => cancelInvoice(activeCompany.companyPublicId, invoice.publicId, reason.trim()))
    if (updated) onDone(updated)
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title={`Anular la factura ${invoice.officialNumber ?? ''}`.trim()}
      description="Se emite una nota crédito por el total. No se puede deshacer."
      footer={
        <>
          <Button onClick={onClose}>Conservar la factura</Button>
          <Button variant="danger" type="submit" form="cancel-invoice-form" loading={submitting} disabled={!reason.trim()}>
            Anular
          </Button>
        </>
      }
    >
      <form id="cancel-invoice-form" className="grid gap-3.5" onSubmit={submit} noValidate>
        {error && <Alert tone="error">{error}</Alert>}
        <Field id="cancel-reason" label="Motivo" help="Va en la nota crédito.">
          <Textarea id="cancel-reason" rows={3} maxLength={CANCEL_REASON_MAX_LENGTH} value={reason} onChange={(e) => setReason(e.target.value)} />
        </Field>
      </form>
    </Dialog>
  )
}
