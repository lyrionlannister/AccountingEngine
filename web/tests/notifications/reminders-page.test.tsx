import { fireEvent, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { mockApi, renderAppAt } from '../helpers/render-app'

const reminder = {
  publicId: 'r1', title: 'Pagar nómina', detail: null, dueAtUtc: '2026-12-27T21:00:00Z', timeZoneId: 'America/Bogota', recurrence: 'None',
  status: 'Scheduled', urgent: false, source: 'Screen', isMine: true, assignedToMe: false, isAssigned: true, seriesId: 's1', notifiedAt: null, completedAt: null,
}
const members = [{ membershipPublicId: 'm2', userPublicId: 'u2', email: 'beto@acme.test', role: 'Accountant' }]

describe('Editar un recordatorio', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  const edit = async () => {
    const fetchMock = mockApi([
      { match: (u, m) => u.endsWith('/reminders/r1') && m === 'PUT', body: reminder },
      { match: (u) => u.endsWith('/reminders'), body: [reminder] },
      { match: (u) => u.endsWith('/memberships'), body: members },
    ])
    renderAppAt('/recordatorios')
    fireEvent.click(await screen.findByRole('button', { name: 'Editar' }))
    return fetchMock
  }
  const sent = (fetchMock: ReturnType<typeof mockApi>) => {
    const call = fetchMock.mock.calls.find((c) => (c[1] as RequestInit | undefined)?.method === 'PUT')
    return call && JSON.parse((call[1] as RequestInit).body as string)
  }

  it('guardar sin tocar nada conserva la hora y a quién está asignado', async () => {
    const fetchMock = await edit()
    fireEvent.click(screen.getByRole('button', { name: 'Guardar cambios' }))
    await waitFor(() => expect(sent(fetchMock)).toBeDefined())
    expect(sent(fetchMock)).toMatchObject({ dueAtUtc: '2026-12-27T21:00:00.000Z', keepAssignee: true, assignedUserPublicId: null })
  })

  it('elegir a otra persona sí la reasigna', async () => {
    const fetchMock = await edit()
    fireEvent.change(await screen.findByLabelText(/Asignar a/), { target: { value: 'u2' } })
    fireEvent.click(screen.getByRole('button', { name: 'Guardar cambios' }))
    await waitFor(() => expect(sent(fetchMock)).toBeDefined())
    expect(sent(fetchMock)).toMatchObject({ keepAssignee: false, assignedUserPublicId: 'u2' })
  })

  it('cancelar la edición vacía el formulario: lo escrito no se vuelve un recordatorio nuevo', async () => {
    await edit()
    expect(screen.getByLabelText('Título')).toHaveValue('Pagar nómina')
    fireEvent.click(screen.getByRole('button', { name: 'Cancelar edición' }))
    expect(screen.getByLabelText('Título')).toHaveValue('')
    expect(screen.getByRole('button', { name: 'Crear recordatorio' })).toBeDisabled()
  })
})
