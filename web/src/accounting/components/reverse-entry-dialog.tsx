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
import { useCurrentPeriod } from '../hooks/use-current-period'
import { reverseDateError } from '../utils/reverse-date-error'
import { findUnavailableAccounts, reverseJournalEntry } from '../utils/journal-api'
import { unavailableAccountsMessage } from '../utils/unavailable-accounts-message'

/** Reversa: crea una póliza espejo (Debe y Haber intercambiados) en el período de la original. */
export const ReverseEntryDialog = ({ entry, open, onClose }: ReverseEntryDialogProps) => {
  const navigate = useNavigate()
  const { accessToken, activeCompany } = useAuth()
  const { terms } = useActiveCompany()
  const { periods } = useCurrentPeriod()
  const period = periods.find((p) => p.publicId === entry.accountingPeriodPublicId)
  const [entryDate, setEntryDate] = useState(entry.entryDate)
  const [description, setDescription] = useState(
    `${terms.reversalNoun} de ${terms.entry.toLowerCase()} ${entry.voucherTypeCode} ${entry.sequenceNumber ?? ''}`.trim(),
  )
  const [submitting, setSubmitting] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const dateError = reverseDateError(entryDate, period, terms)
  const canSubmit = !submitting && !dateError && Boolean(description.trim())

  const onSubmit = async (e: FormEvent) => {
    e.preventDefault()
    if (!canSubmit || !accessToken || !activeCompany) return
    setSubmitting(true)
    setError(null)
    try {
      const unavailable = await findUnavailableAccounts(
        activeCompany.companyPublicId,
        entry.lines.map((l) => ({ publicId: l.accountPublicId, label: `${l.accountCode} · ${l.accountName}` })),
        accessToken,
      )
      if (unavailable.length > 0) {
        setError(
          unavailableAccountsMessage(
            unavailable.map((a) => a.label),
            {
              one: `La ${terms.reversalNoun.toLowerCase()} usa las mismas cuentas que la original, así que no se puede reversar mientras siga inactiva. No se envió nada.`,
              many: `La ${terms.reversalNoun.toLowerCase()} usa las mismas cuentas que la original, así que no se puede reversar mientras sigan inactivas. No se envió nada.`,
            },
          ),
        )
        setSubmitting(false)
        return
      }
      const result = await reverseJournalEntry(
        activeCompany.companyPublicId,
        entry.publicId,
        { entryDate, description: description.trim() },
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
      title={`${terms.reverseVerb} ${terms.entry.toLowerCase()}`}
      description="Se crea una nueva con los importes invertidos en el mismo período. La original no se modifica."
      footer={
        <>
          <Button size="md" variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
          <Button size="md" variant="primary" type="submit" form="reverse-entry-form" loading={submitting} disabled={!canSubmit}>
            {terms.confirmReversal}
          </Button>
        </>
      }
    >
      <form id="reverse-entry-form" className="grid gap-3.5" onSubmit={onSubmit} noValidate>
        {error && <Alert tone="error">{error}</Alert>}
        <Field
          id="reverse-date"
          label="Fecha"
          tone={dateError ? 'error' : 'default'}
          help={dateError ?? (period ? `Dentro de ${period.name}.` : undefined)}
        >
          <Input
            id="reverse-date"
            type="date"
            value={entryDate}
            min={period?.startDate}
            max={period?.endDate}
            invalid={Boolean(dateError)}
            onChange={(e) => setEntryDate(e.target.value)}
          />
        </Field>
        <Field id="reverse-description" label="Descripción">
          <Input id="reverse-description" maxLength={500} value={description} onChange={(e) => setDescription(e.target.value)} />
        </Field>
      </form>
    </Dialog>
  )
}
