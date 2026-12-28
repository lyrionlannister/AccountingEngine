import { afterEach, describe, expect, it, vi } from 'vitest'
import {
  formatDateTime,
  groupReminders,
  localeForCountry,
  recurrenceLabel,
  localInputToUtcIso,
  statusLabel,
  utcIsoToLocalInput,
} from '../../src/notifications/utils/notification-format'
import type { Reminder } from '../../src/notifications/types/notifications'

const reminder = (overrides: Partial<Reminder>): Reminder => ({
  publicId: 'r1', title: 'Pagar nómina', detail: null, dueAtUtc: '2026-12-27T21:00:00Z',
  timeZoneId: 'America/Bogota', recurrence: 'None', status: 'Scheduled', urgent: false,
  source: 'Screen', isMine: true, assignedToMe: false, isAssigned: false, seriesId: 's1',
  notifiedAt: null, completedAt: null, ...overrides,
})

describe('notification-format', () => {
  afterEach(() => vi.unstubAllEnvs())

  it('locale por país de la empresa', () => {
    expect(localeForCountry('CO')).toBe('es-CO')
    expect(localeForCountry('MX')).toBe('es-MX')
    expect(localeForCountry(undefined)).toBe('es-MX')
  })

  it('etiquetas en español', () => {
    expect(recurrenceLabel('Monthly')).toBe('Cada mes')
    expect(statusLabel('Snoozed')).toBe('Pospuesto')
  })

  it('agrupa próximos, recurrentes y completados', () => {
    const groups = groupReminders([
      reminder({ publicId: 'a' }),
      reminder({ publicId: 'b', recurrence: 'Weekly' }),
      reminder({ publicId: 'c', status: 'Completed' }),
      reminder({ publicId: 'd', status: 'Cancelled', recurrence: 'Daily' }),
    ])
    expect(groups.upcoming.map((r) => r.publicId)).toEqual(['a', 'b'])
    expect(groups.recurring.map((r) => r.publicId)).toEqual(['b'])
    expect(groups.completed.map((r) => r.publicId)).toEqual(['c', 'd'])
  })

  it('la fecha de un recordatorio se edita en la hora local, no en UTC', () => {
    vi.stubEnv('TZ', 'America/Bogota')
    expect(utcIsoToLocalInput('2026-12-27T21:00:00Z')).toBe('2026-12-27T16:00')
    expect(localInputToUtcIso(utcIsoToLocalInput('2026-12-27T21:00:00Z'))).toBe('2026-12-27T21:00:00.000Z')
  })

  it('formatea con la zona del recordatorio', () => {
    const text = formatDateTime('2026-12-27T21:00:00Z', 'CO', 'America/Bogota')
    expect(text).toContain('2026')
    expect(text).toContain('4:00')
  })
})
