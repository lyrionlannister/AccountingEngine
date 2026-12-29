import { useState } from 'react'
import { ApiError } from '../../lib/http'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Dialog } from '../../ui/components/dialog'
import type { ConfirmActionDialogProps } from '../props/confirm-action-dialog-props'

/** Confirmación de una acción sobre un registro (desactivar/activar): el rechazo del API se muestra aquí. */
export const ConfirmActionDialog = ({ title, description, confirmLabel, onConfirm, onClose, onDone }: ConfirmActionDialogProps) => {
  const [submitting, setSubmitting] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const confirm = async () => {
    setSubmitting(true)
    setError(null)
    try {
      await onConfirm()
      onDone()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo completar la acción. Intenta de nuevo.')
      setSubmitting(false)
    }
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title={title}
      footer={
        <>
          <Button size="md" variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
          <Button size="md" variant="danger" loading={submitting} onClick={confirm}>
            {confirmLabel}
          </Button>
        </>
      }
    >
      <div className="grid gap-3.5">
        {error && <Alert tone="error">{error}</Alert>}
        <p className="text-sm text-text">{description}</p>
      </div>
    </Dialog>
  )
}
