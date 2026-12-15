import { useState } from 'react'
import type { FormEvent } from 'react'
import { useAuth } from '../../auth/hooks/use-auth'
import { useSubmit } from '../../lib/hooks/use-submit'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Dialog } from '../../ui/components/dialog'
import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import type { CreatePeriodDialogProps } from '../props/create-period-dialog-props'
import { localToday } from '../utils/default-entry-date'
import { createAccountingPeriod } from '../utils/masters-api'
import { overlappingPeriod, suggestNextPeriod } from '../utils/next-period'

/** Alta de un período abierto. Propone el mes siguiente al último; no puede cruzarse con otro período. */
export const CreatePeriodDialog = ({ periods, onClose, onCreated }: CreatePeriodDialogProps) => {
  const { accessToken, activeCompany } = useAuth()
  const { submitting, error, fieldError, run } = useSubmit()
  const [suggestion] = useState(() => suggestNextPeriod(periods, localToday()))
  const [name, setName] = useState(suggestion.name)
  const [startDate, setStartDate] = useState(suggestion.startDate)
  const [endDate, setEndDate] = useState(suggestion.endDate)

  const rangeError =
    !startDate || !endDate
      ? 'Indica las dos fechas.'
      : endDate <= startDate
        ? 'La fecha de fin debe ser posterior a la de inicio.'
        : (() => {
            const other = overlappingPeriod(periods, startDate, endDate)
            return other ? `Se cruza con ${other.name}: los períodos no pueden solaparse.` : null
          })()
  const canSubmit = !submitting && Boolean(name.trim()) && !rangeError

  const onSubmit = async (e: FormEvent) => {
    e.preventDefault()
    if (!canSubmit || !accessToken || !activeCompany) return
    const created = await run(() => createAccountingPeriod(activeCompany.companyPublicId, { name: name.trim(), startDate, endDate }, accessToken))
    if (created) onCreated(created)
  }

  const endError = fieldError('endDate') ?? rangeError

  return (
    <Dialog
      open
      onClose={onClose}
      title="Nuevo período"
      description="Se crea abierto. No puede cruzarse con otro período ni caer en un ejercicio cerrado."
      footer={
        <>
          <Button size="md" variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
          <Button size="md" variant="primary" type="submit" form="period-form" loading={submitting} disabled={!canSubmit}>
            Crear período
          </Button>
        </>
      }
    >
      <form id="period-form" className="grid gap-3.5" onSubmit={onSubmit} noValidate>
        {error && <Alert tone="error">{error}</Alert>}
        <Field id="period-name" label="Nombre" tone={fieldError('name') ? 'error' : 'default'} help={fieldError('name')}>
          <Input id="period-name" maxLength={100} value={name} invalid={!!fieldError('name')} onChange={(e) => setName(e.target.value)} />
        </Field>
        <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
          <Field id="period-start" label="Inicio">
            <Input id="period-start" type="date" value={startDate} onChange={(e) => setStartDate(e.target.value)} />
          </Field>
          <Field id="period-end" label="Fin" tone={endError ? 'error' : 'default'} help={endError ?? undefined}>
            <Input id="period-end" type="date" value={endDate} invalid={Boolean(endError)} onChange={(e) => setEndDate(e.target.value)} />
          </Field>
        </div>
      </form>
    </Dialog>
  )
}
