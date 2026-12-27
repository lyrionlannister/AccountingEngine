import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { App } from '../../src/app'
import { AuthProvider } from '../../src/auth/components/auth-provider'

const renderAtLogin = () =>
  render(
    <MemoryRouter initialEntries={['/login']}>
      <AuthProvider>
        <App />
      </AuthProvider>
    </MemoryRouter>,
  )

describe('LoginPage', () => {
  beforeEach(() => {
    sessionStorage.clear()
  })

  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('logs in and redirects to the panel', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockImplementation(async (url: string) =>
        url.endsWith('/auth/me')
          ? new Response(JSON.stringify({ title: 'No autorizado' }), { status: 401 })
          : new Response(JSON.stringify({ memberships: [{ companyPublicId: 'c-acme', companyName: 'Acme', role: 0 }] }), { status: 200 }),
      ),
    )

    renderAtLogin()

    fireEvent.change(screen.getByLabelText('Correo'), { target: { value: 'owner@acme.test' } })
    fireEvent.change(screen.getByLabelText('Contraseña'), { target: { value: 's3cret' } })
    fireEvent.click(screen.getByRole('button', { name: 'Iniciar sesión' }))

    await waitFor(() => expect(screen.getByRole('heading', { name: 'Panel financiero' })).toBeInTheDocument())
    expect(fetch).toHaveBeenCalledWith(
      '/api/auth/login',
      expect.objectContaining({ method: 'POST', body: JSON.stringify({ email: 'owner@acme.test', password: 's3cret' }) }),
    )
  })

  it('shows the server error without navigating away', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockImplementation(async () => new Response(JSON.stringify({ title: 'Credenciales inválidas' }), { status: 401 })),
    )

    renderAtLogin()

    fireEvent.change(screen.getByLabelText('Correo'), { target: { value: 'owner@acme.test' } })
    fireEvent.change(screen.getByLabelText('Contraseña'), { target: { value: 'wrong' } })
    fireEvent.click(screen.getByRole('button', { name: 'Iniciar sesión' }))

    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Credenciales inválidas'))
    expect(screen.getByRole('heading', { name: 'Iniciar sesión' })).toBeInTheDocument()
  })

  it('con verificación en dos pasos explica que la web no la admite y no entra', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockImplementation(async (url: string) =>
        url.endsWith('/auth/me')
          ? new Response(JSON.stringify({ title: 'No autorizado' }), { status: 401 })
          : new Response(JSON.stringify({ memberships: [], mfaChallenge: 'reto' }), { status: 200 }),
      ),
    )

    renderAtLogin()

    fireEvent.change(screen.getByLabelText('Correo'), { target: { value: 'admin@acme.test' } })
    fireEvent.change(screen.getByLabelText('Contraseña'), { target: { value: 's3cret' } })
    fireEvent.click(screen.getByRole('button', { name: 'Iniciar sesión' }))

    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('verificación en dos pasos'))
    expect(screen.getByRole('heading', { name: 'Iniciar sesión' })).toBeInTheDocument()
    expect(sessionStorage.getItem('ae_session')).toBeNull()
  })

  it('una pestaña nueva con la cookie de sesión vigente entra sin pedir la contraseña', async () => {
    const me = { userId: 7, email: 'ana@acme.mx', memberships: [{ companyPublicId: 'c-acme', companyName: 'Acme', role: 0 }], expiresAt: '2100-01-01T00:00:00Z' }
    vi.stubGlobal(
      'fetch',
      vi.fn().mockImplementation(async (url: string) =>
        url.endsWith('/auth/me') ? new Response(JSON.stringify(me), { status: 200 }) : new Response(JSON.stringify([]), { status: 200 }),
      ),
    )

    render(
      <MemoryRouter initialEntries={['/panel']}>
        <AuthProvider>
          <App />
        </AuthProvider>
      </MemoryRouter>,
    )

    await waitFor(() => expect(screen.getByRole('heading', { name: 'Panel financiero' })).toBeInTheDocument())
    expect(screen.queryByRole('dialog', { name: 'Tu sesión venció' })).not.toBeInTheDocument()
  })

  it('una pestaña nueva sin cookie de sesión va al login, sin el aviso de sesión vencida', async () => {
    vi.stubGlobal('fetch', vi.fn().mockImplementation(async () => new Response(JSON.stringify({ title: 'No autorizado' }), { status: 401 })))

    render(
      <MemoryRouter initialEntries={['/panel']}>
        <AuthProvider>
          <App />
        </AuthProvider>
      </MemoryRouter>,
    )

    await waitFor(() => expect(screen.getByRole('heading', { name: 'Iniciar sesión' })).toBeInTheDocument())
    expect(screen.queryByRole('dialog', { name: 'Tu sesión venció' })).not.toBeInTheDocument()
  })
})
