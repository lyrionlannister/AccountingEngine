import { fireEvent, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { calledUrls, mockApi, paged, renderAppAt } from '../helpers/render-app'

const entry = { publicId: 'e1', type: 'MemberRoleChanged', occurredAt: '2026-03-01T15:00:00Z', actorUserId: 1, actorEmail: 'ana@acme.test', subjectUserId: 2, subjectEmail: 'beto@acme.test', companyPublicId: 'c-acme', companyName: 'Acme', ip: '10.0.0.1', detail: null }

describe('Accesos', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('muestra la actividad propia y, a un administrador, la de la empresa', async () => {
    const fetchMock = mockApi([{ match: (u) => u.includes('/audit/system/mine') || u.includes('/system-audit'), body: paged([entry]) }])
    renderAppAt('/accesos')
    expect(await screen.findByText('beto@acme.test')).toBeInTheDocument()
    expect(calledUrls(fetchMock).some((u) => u.startsWith('/api/audit/system/mine?'))).toBe(true)

    fireEvent.click(screen.getByRole('tab', { name: 'De la empresa' }))
    fireEvent.change(screen.getByLabelText('Evento'), { target: { value: 'LoginFailed' } })
    await waitFor(() =>
      expect(calledUrls(fetchMock).some((u) => u.startsWith('/api/companies/c-acme/system-audit?') && u.includes('type=LoginFailed'))).toBe(true),
    )
  })

  it('un contador solo tiene la suya, aunque escriba la dirección de la otra', async () => {
    const fetchMock = mockApi([{ match: (u) => u.includes('/audit/system/mine'), body: paged([]) }])
    renderAppAt('/accesos?ver=empresa', 1)
    expect(await screen.findByText('No hay eventos con estos filtros.')).toBeInTheDocument()
    expect(screen.queryByRole('tab')).not.toBeInTheDocument()
    expect(calledUrls(fetchMock).some((u) => u.includes('/system-audit'))).toBe(false)
  })
})
