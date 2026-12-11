import { useState } from 'react'
import type { FormEvent } from 'react'
import { useAuth } from '../../auth/hooks/use-auth'
import { useSubmit } from '../../lib/hooks/use-submit'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Dialog } from '../../ui/components/dialog'
import { Field } from '../../ui/components/field'
import { Textarea } from '../../ui/components/textarea'
import type { ResolveReopenDialogProps } from '../props/resolve-reopen-dialog-props'
import { resolvePeriodReopen } from '../utils/journal-api'

/** Aprobar (reabre el período) o rechazar una solicitud de reapertura, con una nota opcional. */
export const ResolveReopenDialog = ({ request, approve, requesterLabel, onClose, onResolved }: ResolveReopenDialogProps) => {
  const { accessToken, activeCompany } = useAuth()
  const { submitting, error, run } = useSubmit()
  const [notes, setNotes] = useState('')

  const onSubmit = async (e: FormEvent) => {
    e.preventDefault()
    if (submitting || !accessToken || !activeCompany) return
    const result = await run(() => resolvePeriodReopen(activeCompany.companyPublicId, request.publicId, approve, notes.trim() || null, accessToken))
    if (result) onResolved()
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title={approve ? 'Aprobar reapertura' : 'Rechazar reapertura'}
      description={`Pedida por ${requesterLabel}`}
      footer={
        <>
          <Button size="md" variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
          <Button size="md" variant={approve ? 'primary' : 'danger'} type="submit" form="reopen-resolve-form" loading={submitting}>
            {approve ? 'Aprobar y reabrir' : 'Rechazar'}
          </Button>
        </>
      }
    >
      <form id="reopen-resolve-form" className="grid gap-3.5" onSubmit={onSubmit} noValidate>
        {error && <Alert tone="error">{error}</Alert>}
        <Alert tone="warning">
          El API todavía no informa a qué período ni con qué motivo se pidió esta solicitud: confírmalo con quien la pidió
          antes de resolverla.
        </Alert>
        <Field id="reopen-notes" label="Nota de la resolución" optional>
          <Textarea id="reopen-notes" rows={3} maxLength={500} value={notes} onChange={(e) => setNotes(e.target.value)} />
        </Field>
      </form>
    </Dialog>
  )
}
