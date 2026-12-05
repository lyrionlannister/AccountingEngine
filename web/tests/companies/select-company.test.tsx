import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { App } from '../../src/app'
import { AuthProvider } from '../../src/auth/components/auth-provider'
import { SESSION_STORAGE_KEY } from '../../src/auth/constants/session-storage'

const acme = { companyPublicId: 'c-acme', companyName: 'Acme SA de CV', role: 0 }
const beta = { companyPublicId: 'c-beta', companyName: 'Beta SAS', role: 1 }

const renderApp = (path: string) =>
  render(
    <MemoryRouter initialEntries={[path]}>
      <AuthProvider>
        <App />
      </AuthProvider>
    </MemoryRouter>,
  )

const loginWith = async (memberships: unknown[]) => {
  vi.stubGlobal(
    'fetch',
    vi.fn().mockResolvedValue(new Response(JSON.stringify({ accessToken: 'token-123', memberships }), { status: 200 })),
  )
  renderApp('/login')
  fireEvent.change(screen.getByLabelText('Correo'), { target: { value: 'owner@acme.test' } })
  fireEvent.change(screen.getByLabelText('Contraseña'), { target: { value: 's3cret' } })
  fireEvent.click(screen.getByRole('button', { name: 'Iniciar sesión' }))
}

describe('Empresa activa', () => {
  beforeEach(() => sessionStorage.clear())
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('con una sola empresa la fija al iniciar sesión y entra al panel', async () => {
    await loginWith([acme])

    await waitFor(() => expect(screen.getByRole('heading', { name: 'Panel financiero' })).toBeInTheDocument())
    expect(screen.getByText('Acme SA de CV')).toBeInTheDocument()
    expect(JSON.parse(sessionStorage.getItem(SESSION_STORAGE_KEY)!).activeCompanyPublicId).toBe('c-acme')
  })

  it('con dos o más empresas pide elegir y luego entra al panel de la elegida', async () => {
    await loginWith([acme, beta])

    await waitFor(() => expect(screen.getByRole('heading', { name: 'Elige una empresa' })).toBeInTheDocument())
    expect(screen.queryByRole('heading', { name: 'Panel financiero' })).not.toBeInTheDocument()
    expect(screen.getByText('Contador')).toBeInTheDocument()

    fireEvent.click(screen.getByRole('button', { name: /Beta SAS/ }))

    await waitFor(() => expect(screen.getByRole('heading', { name: 'Panel financiero' })).toBeInTheDocument())
    expect(screen.getByText('Beta SAS')).toBeInTheDocument()
  })

  it('sin empresas muestra un estado vacío explicativo, nunca el layout', async () => {
    await loginWith([])

    await waitFor(() => expect(screen.getByRole('heading', { name: 'No tienes empresas asignadas' })).toBeInTheDocument())
    expect(screen.queryByRole('heading', { name: 'Panel financiero' })).not.toBeInTheDocument()
  })

  it('una ruta protegida sin empresa activa redirige al selector', () => {
    sessionStorage.setItem(SESSION_STORAGE_KEY, JSON.stringify({ accessToken: 't', memberships: [acme, beta], activeCompanyPublicId: null }))

    renderApp('/polizas')

    expect(screen.getByRole('heading', { name: 'Elige una empresa' })).toBeInTheDocument()
  })

  it('"Cambiar empresa" vuelve al selector', async () => {
    sessionStorage.setItem(SESSION_STORAGE_KEY, JSON.stringify({ accessToken: 't', memberships: [acme, beta], activeCompanyPublicId: 'c-acme' }))
    renderApp('/panel')

    fireEvent.click(screen.getByRole('button', { name: 'Menú de usuario' }))
    fireEvent.click(screen.getByRole('menuitem', { name: 'Cambiar empresa' }))

    await waitFor(() => expect(screen.getByRole('heading', { name: 'Elige una empresa' })).toBeInTheDocument())
  })
})
