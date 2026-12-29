import { act, fireEvent, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { BACKGROUND_ACTIVITY_WINDOW_MS } from '../../src/lib/utils/user-activity'
import { calledUrls, mockApi, renderAppAt } from '../helpers/render-app'

describe('Campana de notificaciones', () => {
  afterEach(() => {
    vi.useRealTimers()
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('sin nadie usando la pantalla deja de consultar: si no, la sesión nunca vencería por inactividad', async () => {
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval', 'Date'] })
    const fetchMock = mockApi([{ match: (u) => u.endsWith('/unread-count'), body: { count: 3 } }])
    renderAppAt('/cuenta')
    fireEvent.pointerDown(document.body)
    const polls = () => calledUrls(fetchMock).filter((u) => u.endsWith('/unread-count')).length
    await waitFor(() => expect(screen.getByRole('button', { name: 'Notificaciones, 3 sin leer' })).toBeInTheDocument())
    await act(async () => vi.advanceTimersByTime(60_000))
    const active = polls()
    expect(active).toBeGreaterThan(1)

    await act(async () => vi.advanceTimersByTime(BACKGROUND_ACTIVITY_WINDOW_MS))
    const idle = polls()
    await act(async () => vi.advanceTimersByTime(5 * 60_000))
    expect(polls()).toBe(idle)
    fireEvent.pointerDown(document.body)
    await act(async () => vi.advanceTimersByTime(60_000))
    expect(polls()).toBe(idle + 1)
  })
})

describe('Campana en vivo', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('al aviso del hub vuelve a leer el contador sin esperar el sondeo', async () => {
    let count = 1
    const fetchMock = vi.fn().mockImplementation(async (url: string) => {
      if (url.endsWith('/unread-count')) return new Response(JSON.stringify({ count }), { status: 200 })
      if (url.includes('/notifications')) return new Response(JSON.stringify([]), { status: 200 })
      return new Response(JSON.stringify({ title: 'No encontrado' }), { status: 404 })
    })
    vi.stubGlobal('fetch', fetchMock)
    renderAppAt('/cuenta')
    await waitFor(() => expect(screen.getByRole('button', { name: 'Notificaciones, 1 sin leer' })).toBeInTheDocument())

    count = 4
    act(() => window.dispatchEvent(new Event('esquadra:notification-created')))

    await waitFor(() => expect(screen.getByRole('button', { name: 'Notificaciones, 4 sin leer' })).toBeInTheDocument())
  })
})
