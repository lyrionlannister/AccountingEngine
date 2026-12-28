import { act, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { renderAppAt } from '../helpers/render-app'

const hub = vi.hoisted(() => ({ handlers: {} as Record<string, () => void>, url: '', stop: vi.fn() }))

vi.mock('@microsoft/signalr', () => ({
  HttpTransportType: { WebSockets: 1 },
  LogLevel: { None: 6 },
  HubConnectionBuilder: class {
    withUrl(url: string) {
      hub.url = url
      return this
    }
    configureLogging() {
      return this
    }
    build() {
      return {
        on: (event: string, handler: () => void) => {
          hub.handlers[event] = handler
        },
        onclose: () => {},
        start: async () => {},
        stop: hub.stop,
      }
    }
  },
}))

describe('Canal en vivo de la sesión', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
    hub.handlers = {}
  })

  const start = async (alive: { value: boolean }) => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockImplementation(async (url: string) => {
        if (url.endsWith('/auth/hub-ticket')) return new Response(JSON.stringify({ ticket: 'a+b' }), { status: 200 })
        return new Response(JSON.stringify({ title: 'x' }), { status: alive.value ? 404 : 401 })
      }),
    )
    renderAppAt('/cuenta')
    await waitFor(() => expect(hub.handlers.session_expired).toBeDefined())
  }

  it('si el servidor cerró esta sesión, pide volver a entrar sin esperar a la siguiente acción', async () => {
    const alive = { value: true }
    await start(alive)
    expect(hub.url).toBe('/hubs/sessions?ticket=a%2Bb')
    alive.value = false
    act(() => hub.handlers.session_expired())
    expect(await screen.findByRole('dialog', { name: 'Tu sesión venció' })).toBeInTheDocument()
  })

  it('si la que se cerró fue otra sesión del mismo usuario, no interrumpe', async () => {
    await start({ value: true })
    await act(async () => hub.handlers.session_expired())
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })
})
