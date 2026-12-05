import { useState } from 'react'
import type { FormEvent } from 'react'
import { useNavigate } from 'react-router'
import { useAuth } from '../../auth/hooks/use-auth'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { ApiError } from '../../lib/http'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Dialog } from '../../ui/components/dialog'
import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import type { ReverseEntryDialogProps } from '../props/reverse-entry-dialog-props'
import { recalculateBalances, reverseJournalEntry } from '../utils/journal-api'

/** Reversa: crea una póliza espejo (Debe y Haber intercambiados) en el período de la original. */
export const ReverseEntryDialog = ({ entry, open, onClose }: ReverseEntryDialogProps) => {
  const navigate = useNavigate()
  const { accessToken, activeCompany } = useAuth()
  const { terms } = useActiveCompany()
  const [entryDate, setEntryDate] = useState(entry.entryDate)
  const [description, setDescription] = useState(
    `Reversa de ${terms.entry.toLowerCase()} ${entry.voucherTypeCode} ${entry.sequenceNumber ?? ''}`.trim(),
  )
  const [submitting, setSubmitting] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const onSubmit = async (e: FormEvent) => {
    e.preventDefault()
    if (!accessToken || !activeCompany || !description.trim()) return
    setSubmitting(true)
    setError(null)
    try {
      const result = await reverseJournalEntry(
        activeCompany.companyPublicId,
        entry.publicId,
        { entryDate, description: description.trim() },
        accessToken,
      )
      await recalculateBalances(
        activeCompany.companyPublicId,
        entry.accountingPeriodPublicId,
        entry.lines.map((l) => l.accountPublicId),
        accessToken,
      )
      onClose()
      navigate(`/polizas/${result.publicId}`)
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo revertir. Intenta de nuevo.')
      setSubmitting(false)
    }
  }

  return (
    <Dialog
      open={open}
      onClose={onClose}
      title={`Reversar ${terms.entry.toLowerCase()}`}
      description="Se crea una nueva con los importes invertidos en el mismo período. La original no se modifica."
      footer={
        <>
          <Button size="md" variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
          <Button size="md" variant="primary" type="submit" form="reverse-entry-form" loading={submitting} disabled={!description.trim()}>
            Confirmar reversa
          </Button>
        </>
      }
    >
      <form id="reverse-entry-form" className="grid gap-3.5" onSubmit={onSubmit} noValidate>
        {error && <Alert tone="error">{error}</Alert>}
        <Field id="reverse-date" label="Fecha">
          <Input id="reverse-date" type="date" value={entryDate} onChange={(e) => setEntryDate(e.target.value)} />
        </Field>
        <Field id="reverse-description" label="Descripción">
          <Input id="reverse-description" maxLength={500} value={description} onChange={(e) => setDescription(e.target.value)} />
        </Field>
      </form>
    </Dialog>
  )
}
