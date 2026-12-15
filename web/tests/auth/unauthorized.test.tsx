import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { App } from '../../src/app'
import { AuthProvider } from '../../src/auth/components/auth-provider'
import { SESSION_STORAGE_KEY } from '../../src/auth/constants/session-storage'
import { IDLE_TIMEOUT_MS, IDLE_WARNING_MS } from '../../src/auth/constants/session-timing'
import { sessionWarning } from '../../src/auth/utils/session-warning'
import { getJson } from '../../src/lib/http'
import { paged } from '../helpers/render-app'

const tokenFor = (sub: string, exp = 4102444800) => `x.${btoa(JSON.stringify({ sub, exp })).replace(/=+$/, '')}.y`
const membership = { companyPublicId: 'c-acme', companyName: 'Acme', role: 0 }
const json = (status: number, body: unknown) => new Response(JSON.stringify(body), { status })

const renderApp = (path: string) =>
  render(
    <MemoryRouter initialEntries={[path]}>
      <AuthProvider>
        <App />
      </AuthProvider>
    </MemoryRouter>,
  )

describe('Sesión vencida', () => {
  beforeEach(() => {
    sessionStorage.setItem(
      SESSION_STORAGE_KEY,
      JSON.stringify({ accessToken: tokenFor('7'), memberships: [membership], activeCompanyPublicId: 'c-acme', email: 'ana@acme.mx' }),
    )
  })

  afterEach(() => {
    vi.unstubAllGlobals()
    vi.restoreAllMocks()
    sessionStorage.clear()
  })

  it('un 401 no desmonta la pantalla: pide la contraseña encima y lo capturado sigue ahí al volver a entrar', async () => {
    let expired = false
    vi.stubGlobal(
      'fetch',
      vi.fn().mockImplementation(async (url: string, init?: RequestInit) => {
        if (url.endsWith('/auth/login')) return json(200, { accessToken: tokenFor('7'), memberships: [membership] })
        if (expired) return json(401, { title: 'No autorizado' })
        if (url.includes('/accounting-periods')) return json(200, paged([]))
        if (url.includes('/fiscal-year-closings')) return json(200, [])
        if (url.includes('/audit-trail')) return json(200, paged([]))
        return json(init?.method === 'POST' ? 201 : 200, paged([]))
      }),
    )
    renderApp('/periodos')
    fireEvent.click(await screen.findByRole('button', { name: 'Nuevo período' }))
    fireEvent.change(screen.getByLabelText('Nombre'), { target: { value: 'Período capturado' } })

    expired = true
    await act(async () => {
      await getJson('/companies', tokenFor('7')).catch(() => undefined)
    })

    const reauth = await screen.findByRole('dialog', { name: 'Tu sesión venció' })
    expect(within(reauth).getByLabelText('Correo')).toHaveValue('ana@acme.mx')
    expect(within(reauth).queryByRole('button', { name: 'Cerrar' })).not.toBeInTheDocument()
    fireEvent.keyDown(document, { key: 'Escape' })
    expect(screen.getByRole('dialog', { name: 'Tu sesión venció' })).toBeInTheDocument()

    expired = false
    fireEvent.change(within(reauth).getByLabelText('Contraseña'), { target: { value: 'secreta' } })
    fireEvent.click(within(reauth).getByRole('button', { name: 'Volver a entrar' }))

    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Tu sesión venció' })).not.toBeInTheDocument())
    expect(screen.getByLabelText('Nombre')).toHaveValue('Período capturado')
    expect(JSON.parse(sessionStorage.getItem(SESSION_STORAGE_KEY)!).activeCompanyPublicId).toBe('c-acme')
  })

  it('"Salir" desde el aviso limpia la sesión y lleva al login', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(json(401, { title: 'No autorizado' })))
    renderApp('/panel')

    fireEvent.click(await screen.findByRole('button', { name: 'Salir' }))

    await waitFor(() => expect(screen.getByRole('heading', { name: 'Iniciar sesión' })).toBeInTheDocument())
    expect(sessionStorage.getItem(SESSION_STORAGE_KEY)).toBeNull()
  })

  it('con el token por vencer avisa la hora; al pasar la hora pide volver a entrar', async () => {
    const exp = Math.floor(Date.now() / 1000) + 120
    sessionStorage.setItem(
      SESSION_STORAGE_KEY,
      JSON.stringify({ accessToken: tokenFor('7', exp), memberships: [membership], activeCompanyPublicId: 'c-acme' }),
    )
    vi.stubGlobal('fetch', vi.fn().mockImplementation(async (url: string) => json(200, url.includes('fiscal') ? [] : paged([]))))
    renderApp('/periodos')

    expect(await screen.findByText(/Tu sesión vence a las/)).toBeInTheDocument()
    expect(screen.getByRole('status')).toHaveTextContent('lo que tengas en pantalla no se pierde')
  })
})

describe('sessionWarning', () => {
  const now = 1_800_000_000_000
  it.each([
    ['sin datos', null, null, 'none'],
    ['token lejos y actividad reciente', now / 1000 + 3600, now - 60_000, 'none'],
    ['token a 4 minutos', now / 1000 + 240, now, 'token'],
    ['token vencido', now / 1000 - 1, now, 'expired'],
    ['26 minutos sin actividad', now / 1000 + 3600, now - IDLE_WARNING_MS - 60_000, 'idle'],
    ['30 minutos sin actividad', now / 1000 + 3600, now - IDLE_TIMEOUT_MS, 'expired'],
  ])('%s → %s', (_c, exp, last, kind) => {
    expect(sessionWarning(now, exp as number | null, last as number | null).kind).toBe(kind)
  })
})
