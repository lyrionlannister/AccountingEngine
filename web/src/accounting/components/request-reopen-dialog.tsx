import { useState } from 'react'
import type { FormEvent } from 'react'
import { useAuth } from '../../auth/hooks/use-auth'
import { useSubmit } from '../../lib/hooks/use-submit'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Dialog } from '../../ui/components/dialog'
import { Field } from '../../ui/components/field'
import { Textarea } from '../../ui/components/textarea'
import type { RequestReopenDialogProps } from '../props/request-reopen-dialog-props'
import { formatDate } from '../utils/formatters'
import { requestPeriodReopen } from '../utils/journal-api'

/** Solicitud de reapertura de un período cerrado: queda pendiente hasta que otro administrador la resuelva. */
export const RequestReopenDialog = ({ period, onClose, onRequested }: RequestReopenDialogProps) => {
  const { accessToken, activeCompany } = useAuth()
  const { submitting, error, fieldError, run } = useSubmit()
  const [reason, setReason] = useState('')
  const canSubmit = !submitting && reason.trim().length > 0

  const onSubmit = async (e: FormEvent) => {
    e.preventDefault()
    if (!canSubmit || !accessToken || !activeCompany) return
    const result = await run(() => requestPeriodReopen(activeCompany.companyPublicId, period.publicId, reason.trim(), accessToken))
    if (result) onRequested()
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title={`Solicitar reapertura de ${period.name}`}
      description={`${formatDate(period.startDate)} – ${formatDate(period.endDate)}`}
      footer={
        <>
          <Button size="md" variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
          <Button size="md" variant="primary" type="submit" form="reopen-request-form" loading={submitting} disabled={!canSubmit}>
            Enviar solicitud
          </Button>
        </>
      }
    >
      <form id="reopen-request-form" className="grid gap-3.5" onSubmit={onSubmit} noValidate>
        {error && <Alert tone="error">{error}</Alert>}
        <Field
          id="reopen-reason"
          label="Motivo"
          tone={fieldError('reason') ? 'error' : 'default'}
          help={fieldError('reason') ?? 'Explica qué hay que corregir. Queda en la auditoría junto con la resolución.'}
        >
          <Textarea id="reopen-reason" rows={3} maxLength={500} value={reason} onChange={(e) => setReason(e.target.value)} />
        </Field>
        <Alert tone="info">El período sigue cerrado hasta que otro administrador apruebe la solicitud.</Alert>
      </form>
    </Dialog>
  )
}
