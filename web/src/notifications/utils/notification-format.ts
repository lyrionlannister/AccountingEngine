import type { Reminder } from '../types/notifications'

export const localeForCountry = (countryCode: string | undefined): string =>
  countryCode === 'CO' ? 'es-CO' : 'es-MX'

export const formatDateTime = (iso: string, countryCode: string | undefined, timeZoneId?: string): string =>
  new Intl.DateTimeFormat(localeForCountry(countryCode), {
    dateStyle: 'medium',
    timeStyle: 'short',
    timeZone: timeZoneId,
  }).format(new Date(iso))

export const recurrenceLabel = (recurrence: string): string =>
  ({ None: 'Una vez', Daily: 'Cada día', Weekly: 'Cada semana', Monthly: 'Cada mes', Yearly: 'Cada año' })[recurrence] ?? recurrence

export const statusLabel = (status: string): string =>
  ({ Scheduled: 'Programado', Snoozed: 'Pospuesto', Notified: 'Avisado', Completed: 'Completado', Cancelled: 'Cancelado' })[status] ?? status

export const groupReminders = (reminders: Reminder[]) => ({
  upcoming: reminders.filter((r) => ['Scheduled', 'Snoozed', 'Notified'].includes(r.status)),
  recurring: reminders.filter((r) => r.recurrence !== 'None' && r.status !== 'Cancelled'),
  completed: reminders.filter((r) => r.status === 'Completed' || r.status === 'Cancelled'),
})

/** Convierte el valor de un input datetime-local (hora local del navegador) a ISO UTC. */
export const localInputToUtcIso = (value: string): string => new Date(value).toISOString()

/** Lo inverso: un instante ISO UTC como valor de un input datetime-local, en la hora local del navegador. */
export const utcIsoToLocalInput = (iso: string): string => {
  const date = new Date(iso)
  return new Date(date.getTime() - date.getTimezoneOffset() * 60_000).toISOString().slice(0, 16)
}

export const browserTimeZone = (): string => Intl.DateTimeFormat().resolvedOptions().timeZone || 'UTC'

/** Zonas horarias IANA que ofrece el navegador; si no las enumera, las de Colombia y México y UTC. */
export const timeZoneOptions = (current: string): string[] => {
  const supported =
    typeof Intl.supportedValuesOf === 'function' ? Intl.supportedValuesOf('timeZone') : []
  const zones = supported.length > 0 ? supported : ['America/Bogota', 'America/Mexico_City', 'UTC']
  return zones.includes(current) ? zones : [current, ...zones]
}
