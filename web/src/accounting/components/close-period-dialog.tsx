import { useState } from 'react'
import { useAuth } from '../../auth/hooks/use-auth'
import { ApiError } from '../../lib/http'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Dialog } from '../../ui/components/dialog'
import type { ClosePeriodDialogProps } from '../props/close-period-dialog-props'
import { closeAccountingPeriod } from '../utils/journal-api'
import { formatDate } from '../utils/formatters'

/** Confirmación del cierre: es difícil de deshacer, porque reabrir exige una solicitud aprobada por otro Admin. */
export const ClosePeriodDialog = ({ period, onClose, onClosed }: ClosePeriodDialogProps) => {
  const { accessToken, activeCompany } = useAuth()
  const [submitting, setSubmitting] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const onConfirm = async () => {
    if (!accessToken || !activeCompany) return
    setSubmitting(true)
    setError(null)
    try {
      await closeAccountingPeriod(activeCompany.companyPublicId, period.publicId, accessToken)
      onClosed()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo cerrar el período. Intenta de nuevo.')
      setSubmitting(false)
    }
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title={`Cerrar ${period.name}`}
      description={`${formatDate(period.startDate)} – ${formatDate(period.endDate)}`}
      footer={
        <>
          <Button size="md" variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
          <Button size="md" variant="danger" loading={submitting} onClick={onConfirm}>
            Cerrar período
          </Button>
        </>
      }
    >
      {error && <Alert tone="error">{error}</Alert>}
      <Alert tone="warning">
        Después del cierre no se podrá contabilizar ni revertir en este período. Para volver a abrirlo hace falta una
        solicitud de reapertura aprobada por otro administrador.
      </Alert>
    </Dialog>
  )
}
