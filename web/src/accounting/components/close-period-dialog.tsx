import { useCallback, useEffect, useState } from 'react'
import { AlertTriangle, CheckCircle2, XCircle } from 'lucide-react'
import { useAuth } from '../../auth/hooks/use-auth'
import { ApiError } from '../../lib/http'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Dialog } from '../../ui/components/dialog'
import { PERIOD_CLOSE_CHECKLIST_LABELS } from '../constants/period-close-checklist-labels'
import type { ClosePeriodDialogProps } from '../props/close-period-dialog-props'
import type { PeriodCloseChecklist } from '../types/period-close-checklist'
import { closeAccountingPeriod, getPeriodCloseChecklist } from '../utils/journal-api'
import { formatDate } from '../utils/formatters'

/**
 * Cierre guiado: primero el checklist de precondiciones del API. Lo bloqueante (período abierto,
 * anteriores cerrados, sin borradores) deshabilita el cierre; los avisos (facturas en borrador o
 * rechazadas del rango, reaperturas pendientes, descuadres en borrador) se muestran para resolverlos
 * antes, pero no traban. Sin checklist cargado no se cierra a ciegas.
 */
export const ClosePeriodDialog = ({ period, onClose, onClosed }: ClosePeriodDialogProps) => {
  const { activeCompany } = useAuth()
  const [submitting, setSubmitting] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [checklist, setChecklist] = useState<PeriodCloseChecklist | null>(null)
  const [checklistError, setChecklistError] = useState<string | null>(null)
  const [loadingChecklist, setLoadingChecklist] = useState(true)

  const loadChecklist = useCallback(async () => {
    if (!activeCompany) return
    setLoadingChecklist(true)
    setChecklistError(null)
    try {
      setChecklist(await getPeriodCloseChecklist(activeCompany.companyPublicId, period.publicId))
    } catch (err) {
      setChecklistError(err instanceof ApiError ? err.message : 'No se pudo cargar la lista de revisión.')
    } finally {
      setLoadingChecklist(false)
    }
  }, [activeCompany, period.publicId])

  useEffect(() => {
    if (!activeCompany) return
    let cancelled = false
    getPeriodCloseChecklist(activeCompany.companyPublicId, period.publicId)
      .then((result) => {
        if (!cancelled) setChecklist(result)
      })
      .catch((err: unknown) => {
        if (!cancelled)
          setChecklistError(err instanceof ApiError ? err.message : 'No se pudo cargar la lista de revisión.')
      })
      .finally(() => {
        if (!cancelled) setLoadingChecklist(false)
      })
    return () => {
      cancelled = true
    }
  }, [activeCompany, period.publicId])

  const onConfirm = async () => {
    if (!activeCompany || !checklist?.canClose) return
    setSubmitting(true)
    setError(null)
    try {
      await closeAccountingPeriod(activeCompany.companyPublicId, period.publicId)
      onClosed()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo cerrar el período. Intenta de nuevo.')
      setSubmitting(false)
      void loadChecklist()
    }
  }

  const warnings = checklist?.items.filter((i) => i.status === 'Warning') ?? []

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
          <Button
            size="md"
            variant="danger"
            loading={submitting}
            disabled={loadingChecklist || !checklist?.canClose}
            onClick={onConfirm}
          >
            Cerrar período
          </Button>
        </>
      }
    >
      <div className="grid gap-3.5">
        {error && <Alert tone="error">{error}</Alert>}
        {loadingChecklist && <p className="text-sm text-muted">Revisando el período antes de cerrar…</p>}
        {checklistError && (
          <Alert tone="error">
            {checklistError}{' '}
            <button type="button" className="font-medium underline" onClick={() => void loadChecklist()}>
              Reintentar
            </button>
          </Alert>
        )}
        {checklist && (
          <ul className="grid gap-2" aria-label="Lista de revisión de cierre">
            {checklist.items.map((item) => (
              <li key={item.key} className="flex items-start gap-2 text-sm">
                {item.status === 'Ok' && <CheckCircle2 className="mt-0.5 size-4 shrink-0 text-success" aria-hidden />}
                {item.status === 'Warning' && <AlertTriangle className="mt-0.5 size-4 shrink-0 text-warning" aria-hidden />}
                {item.status === 'Blocking' && <XCircle className="mt-0.5 size-4 shrink-0 text-error" aria-hidden />}
                <span className="min-w-0">
                  <span className="text-text">
                    {PERIOD_CLOSE_CHECKLIST_LABELS[item.key] ?? item.key}
                    {item.count > 0 ? ` (${item.count})` : ''}
                  </span>
                  {item.detail && <span className="block text-xs text-muted">{item.detail}</span>}
                </span>
              </li>
            ))}
          </ul>
        )}
        {checklist && !checklist.canClose && (
          <Alert tone="warning">Resuelve lo marcado en rojo para poder cerrar. La lista se vuelve a revisar al reabrir este diálogo.</Alert>
        )}
        {warnings.length > 0 && checklist?.canClose && (
          <Alert tone="warning">Puedes cerrar, pero quedan avisos por resolver: revísalos antes si deben entrar en este período.</Alert>
        )}
        <Alert tone="warning">
          Después del cierre no se podrá contabilizar ni revertir en este período. Para volver a abrirlo hace falta una
          solicitud de reapertura aprobada por otro administrador.
        </Alert>
      </div>
    </Dialog>
  )
}
