import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { App } from '../../src/app'
import { AuthProvider } from '../../src/auth/components/auth-provider'

const renderAtRegister = () =>
  render(
    <MemoryRouter initialEntries={['/registro']}>
      <AuthProvider>
        <App />
      </AuthProvider>
    </MemoryRouter>,
  )

const fillForm = () => {
  fireEvent.change(screen.getByLabelText('Correo'), { target: { value: 'owner@acme.test' } })
  fireEvent.change(screen.getByLabelText('Contraseña'), { target: { value: 's3cret-password' } })
  fireEvent.change(screen.getByLabelText('Nombre del grupo empresarial'), { target: { value: 'Acme' } })
  fireEvent.change(screen.getByLabelText('Nombre de la empresa'), { target: { value: 'Acme MX' } })
  fireEvent.click(screen.getByRole('button', { name: 'Crear cuenta' }))
}

describe('RegisterPage', () => {
  beforeEach(() => {
    sessionStorage.clear()
  })

  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('enters the panel right after registering when the API opened the session', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockImplementation(async (url: string) => {
        if (url === '/api/users/register')
          return new Response(
            JSON.stringify({
              ownerPublicId: '1', tenantPublicId: '2', companyPublicId: 'c-1', membershipPublicId: '4',
              sessionStarted: true,
            }),
            { status: 201 },
          )
        if (url === '/api/auth/me')
          return new Response(
            JSON.stringify({
              userId: 7,
              email: 'owner@acme.test',
              memberships: [{ companyPublicId: 'c-1', companyName: 'Acme MX', role: 0 }],
              expiresAt: new Date(Date.now() + 3_600_000).toISOString(),
            }),
            { status: 200 },
          )
        return new Response(JSON.stringify({ title: 'no encontrado' }), { status: 404 })
      }),
    )

    renderAtRegister()
    await waitFor(() => expect(screen.getByRole('button', { name: 'Crear cuenta' })).toBeInTheDocument())
    fillForm()

    await waitFor(() => expect(screen.queryByRole('heading', { name: 'Crea tu cuenta' })).not.toBeInTheDocument())
    expect(screen.queryByRole('heading', { name: 'Iniciar sesión' })).not.toBeInTheDocument()
    const stored = JSON.parse(sessionStorage.getItem('ae_session')!)
    expect(stored.email).toBe('owner@acme.test')
    expect(stored.activeCompanyPublicId).toBe('c-1')
  })

  it('sends to login with a notice when the account was created but the session could not be opened', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockImplementation(async (url: string) =>
        url === '/api/users/register'
          ? new Response(
              JSON.stringify({
                ownerPublicId: '1', tenantPublicId: '2', companyPublicId: '3', membershipPublicId: '4',
                sessionStarted: false,
              }),
              { status: 201 },
            )
          : new Response(JSON.stringify({ title: 'Sesión no válida' }), { status: 401 }),
      ),
    )

    renderAtRegister()
    await waitFor(() => expect(screen.getByRole('button', { name: 'Crear cuenta' })).toBeInTheDocument())
    fillForm()

    await waitFor(() => expect(screen.getByRole('heading', { name: 'Iniciar sesión' })).toBeInTheDocument())
    expect(screen.getByText('Tu cuenta quedó registrada. Inicia sesión para continuar.')).toBeInTheDocument()
    expect(fetch).toHaveBeenCalledWith('/api/users/register', expect.objectContaining({ method: 'POST' }))
  })

  it('shows the duplicate email error without navigating away', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockImplementation(async () =>
        new Response(
          JSON.stringify({ title: 'Correo ya registrado', detail: 'Ya existe una cuenta registrada con ese correo.' }),
          { status: 409 },
        ),
      ),
    )

    renderAtRegister()
    fillForm()

    await waitFor(() =>
      expect(screen.getByRole('alert')).toHaveTextContent('Ya existe una cuenta registrada con ese correo.'),
    )
    expect(screen.getByRole('heading', { name: 'Crea tu cuenta' })).toBeInTheDocument()
  })
})
