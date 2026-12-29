import { useEffect, useState } from 'react'
import { PageTitle } from '../../layout/components/page-title'
import { Button } from '../../ui/components/button'
import { Checkbox } from '../../ui/components/checkbox'
import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import { Select } from '../../ui/components/select'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { useAuth } from '../../auth/hooks/use-auth'
import { canPostEntries, isAdmin } from '../../companies/utils/role-permissions'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import { ApiError, getJson, postJson, putJson } from '../../lib/http'
import { KEEP_ASSIGNEE } from '../constants/reminder-assignee'
import type { CompanyMember, NotificationPreference, Reminder } from '../types/notifications'
import {
  browserTimeZone,
  formatDateTime,
  groupReminders,
  localInputToUtcIso,
  recurrenceLabel,
  statusLabel,
  timeZoneOptions,
  utcIsoToLocalInput,
} from '../utils/notification-format'


const Panel = ({ title, children }: { title: string; children: React.ReactNode }) => (
  <section className="rounded-md border border-line bg-surface p-4.5 shadow-card">
    <h2 className="mb-3 font-head text-[15px] font-semibold text-text">{title}</h2>
    {children}
  </section>
)

/** Recordatorios propios y asignados, con preferencias de horas silenciosas. */
export const RemindersPage = () => {
  const { company } = useActiveCompany()
  const { activeCompany } = useAuth()
  const { data, error, loading, reload } = useApiQuery<Reminder[]>('/reminders')
  const [title, setTitle] = useState('')
  const [detail, setDetail] = useState('')
  const [dueLocal, setDueLocal] = useState('')
  const [recurrence, setRecurrence] = useState('None')
  const [urgent, setUrgent] = useState(false)
  const [assignee, setAssignee] = useState('')
  const [members, setMembers] = useState<CompanyMember[]>([])
  const [editing, setEditing] = useState<Reminder | null>(null)
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState<string | null>(null)
  const [formError, setFormError] = useState<string | null>(null)
  const [preference, setPreference] = useState<NotificationPreference | null>(null)

  const base = activeCompany ? `/companies/${activeCompany.companyPublicId}` : null
  const groups = groupReminders(data ?? [])

  useEffect(() => {
    if (!base) return
    getJson<NotificationPreference>(`${base}/notifications/preferences`)
      .then(setPreference)
      .catch(() => undefined)
    if (isAdmin(activeCompany)) {
      getJson<CompanyMember[]>(`${base}/memberships`).then(setMembers).catch(() => undefined)
    }
  }, [base, activeCompany])

  const run = async (action: () => Promise<unknown>, ok: string) => {
    setBusy(true); setFormError(null); setMessage(null)
    try {
      await action()
      setMessage(ok)
      reload()
    } catch (err) {
      setFormError(err instanceof ApiError ? err.message : 'No se pudo completar la acción.')
    } finally {
      setBusy(false)
    }
  }

  const resetForm = () => {
    setTitle(''); setDetail(''); setDueLocal(''); setRecurrence('None'); setUrgent(false); setAssignee(''); setEditing(null)
  }

  const submit = () => {
    if (!base || !title.trim() || !dueLocal) return
    const body = {
      title: title.trim(),
      detail: detail.trim() || null,
      dueAtUtc: localInputToUtcIso(dueLocal),
      timeZoneId: browserTimeZone(),
      recurrence,
      urgent,
      assignedUserPublicId: assignee === KEEP_ASSIGNEE ? null : assignee || null,
      keepAssignee: assignee === KEEP_ASSIGNEE,
    }
    void run(async () => {
      if (editing) await putJson(`${base}/reminders/${editing.publicId}`, body)
      else await postJson(`${base}/reminders`, body)
      resetForm()
    }, editing ? 'Recordatorio actualizado.' : 'Recordatorio creado.')
  }

  const startEdit = (reminder: Reminder) => {
    setEditing(reminder)
    setTitle(reminder.title)
    setDetail(reminder.detail ?? '')
    setDueLocal(utcIsoToLocalInput(reminder.dueAtUtc))
    setRecurrence(reminder.recurrence)
    setUrgent(reminder.urgent)
    setAssignee(reminder.isAssigned ? KEEP_ASSIGNEE : '')
  }

  const action = (reminder: Reminder, name: string, body?: unknown) => {
    if (!base) return
    void run(() => postJson(`${base}/reminders/${reminder.publicId}/${name}`, body), 'Listo.')
  }

  const savePreference = () => {
    if (!base || !preference) return
    void run(() => putJson(`${base}/notifications/preferences`, preference), 'Preferencias guardadas.')
  }

  const renderList = (items: Reminder[], empty: string) => (
    <ul className="divide-y divide-line">
      {items.length === 0 && <li className="py-4 text-sm text-muted">{empty}</li>}
      {items.map((reminder) => (
        <li key={reminder.publicId} className="grid gap-2 py-3 sm:flex sm:items-start sm:justify-between">
          <div className="min-w-0">
            <b className="text-sm text-text">{reminder.title}</b>
            {reminder.assignedToMe && <span className="ml-2 text-xs text-muted">Asignado a ti</span>}
            {reminder.detail && <p className="text-xs text-muted">{reminder.detail}</p>}
            <p className="mt-1 text-xs text-muted">
              {formatDateTime(reminder.dueAtUtc, company?.countryCode, reminder.timeZoneId)} · {recurrenceLabel(reminder.recurrence)} · {statusLabel(reminder.status)}
              {reminder.urgent ? ' · Urgente' : ''}
            </p>
          </div>
          {['Scheduled', 'Snoozed', 'Notified'].includes(reminder.status) && (
            <div className="flex flex-wrap gap-1.5">
              <Button size="sm" variant="ghost" disabled={busy} onClick={() => startEdit(reminder)}>Editar</Button>
              <Button size="sm" variant="ghost" disabled={busy} onClick={() => action(reminder, 'snooze', { option: '15min' })}>+15 min</Button>
              <Button size="sm" variant="ghost" disabled={busy} onClick={() => action(reminder, 'snooze', { option: '1h' })}>+1 hora</Button>
              <Button size="sm" variant="ghost" disabled={busy} onClick={() => action(reminder, 'snooze', { option: 'tomorrow' })}>Mañana</Button>
              <Button size="sm" variant="secondary" disabled={busy} onClick={() => action(reminder, 'complete')}>Completar</Button>
              <Button size="sm" variant="ghost" disabled={busy} onClick={() => action(reminder, 'cancel')}>Cancelar</Button>
            </div>
          )}
        </li>
      ))}
    </ul>
  )

  return (
    <div className="grid gap-5">
      <PageTitle section="Cuenta" title="Recordatorios" description="Avisos programados para ti y los que te asignen en esta empresa." />
      {message && <p role="status" className="text-sm text-success">{message}</p>}
      {formError && <p role="alert" className="text-sm text-error">{formError}</p>}
      {error && <p role="alert" className="text-sm text-error">{error.message}</p>}

      <Panel title={editing ? 'Editar recordatorio' : 'Nuevo recordatorio'}>
        <div className="grid gap-4 sm:grid-cols-2">
          <Field id="reminder-title" label="Título">
            <Input id="reminder-title" value={title} onChange={(e) => setTitle(e.target.value)} placeholder="Pagar nómina" />
          </Field>
          <Field id="reminder-due" label="Fecha y hora">
            <Input id="reminder-due" type="datetime-local" value={dueLocal} onChange={(e) => setDueLocal(e.target.value)} />
          </Field>
          <Field id="reminder-detail" label="Detalle" optional>
            <Input id="reminder-detail" value={detail} onChange={(e) => setDetail(e.target.value)} />
          </Field>
          <Field id="reminder-recurrence" label="Repetición">
            <Select id="reminder-recurrence" value={recurrence} onChange={(e) => setRecurrence(e.target.value)}>
              <option value="None">Una vez</option>
              <option value="Daily">Cada día</option>
              <option value="Weekly">Cada semana</option>
              <option value="Monthly">Cada mes</option>
              <option value="Yearly">Cada año</option>
            </Select>
          </Field>
          {canPostEntries(activeCompany) && members.length > 0 && (
            <Field id="reminder-assignee" label="Asignar a" optional>
              <Select id="reminder-assignee" value={assignee} onChange={(e) => setAssignee(e.target.value)}>
                {editing?.isAssigned && <option value={KEEP_ASSIGNEE}>Conservar la asignación</option>}
                <option value="">Para mí</option>
                {members.map((member) => (
                  <option key={member.userPublicId} value={member.userPublicId}>{member.email}</option>
                ))}
              </Select>
            </Field>
          )}
          <Checkbox checked={urgent} onChange={(e) => setUrgent(e.target.checked)}>
            Urgente (avisa aunque sea hora silenciosa)
          </Checkbox>
        </div>
        <div className="mt-4 flex gap-2">
          <Button variant="primary" disabled={busy || !title.trim() || !dueLocal} onClick={submit}>
            {editing ? 'Guardar cambios' : 'Crear recordatorio'}
          </Button>
          {editing && <Button variant="ghost" disabled={busy} onClick={resetForm}>Cancelar edición</Button>}
        </div>
      </Panel>

      <Panel title="Próximos">{loading ? <p className="text-sm text-muted">Cargando…</p> : renderList(groups.upcoming, 'No tienes recordatorios próximos.')}</Panel>
      <Panel title="Recurrentes">{renderList(groups.recurring, 'No tienes recordatorios recurrentes.')}</Panel>
      <Panel title="Completados y cancelados">{renderList(groups.completed, 'Todavía no hay recordatorios cerrados.')}</Panel>

      {preference && (
        <Panel title="Preferencias de notificación">
          <div className="grid gap-4 sm:grid-cols-2">
            <Field id="quiet-from" label="Silencio desde" optional>
              <Input id="quiet-from" type="time" value={preference.quietFrom ?? ''}
                onChange={(e) => setPreference({ ...preference, quietFrom: e.target.value || null })} />
            </Field>
            <Field id="quiet-until" label="Silencio hasta" optional>
              <Input id="quiet-until" type="time" value={preference.quietUntil ?? ''}
                onChange={(e) => setPreference({ ...preference, quietUntil: e.target.value || null })} />
            </Field>
            <Checkbox checked={preference.remindersEnabled}
              onChange={(e) => setPreference({ ...preference, remindersEnabled: e.target.checked })}>
              Avisos de recordatorios
            </Checkbox>
            <Checkbox checked={preference.systemEnabled}
              onChange={(e) => setPreference({ ...preference, systemEnabled: e.target.checked })}>
              Avisos del sistema (cobros, facturas)
            </Checkbox>
          </div>
          <div className="mt-4 max-w-80">
            <Field id="preference-timezone" label="Zona horaria" help="Para las horas silenciosas y los avisos. Los urgentes avisan igual.">
              <Select
                id="preference-timezone"
                value={preference.timeZoneId}
                onChange={(e) => setPreference({ ...preference, timeZoneId: e.target.value })}
              >
                {timeZoneOptions(preference.timeZoneId).map((zone) => (
                  <option key={zone} value={zone}>
                    {zone}
                  </option>
                ))}
              </Select>
            </Field>
          </div>
          <Button className="mt-4" variant="primary" disabled={busy} onClick={savePreference}>Guardar preferencias</Button>
        </Panel>
      )}
    </div>
  )
}
