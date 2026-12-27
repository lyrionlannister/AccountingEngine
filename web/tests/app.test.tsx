import { render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { mockApi, paged } from './helpers/render-app'
import { AuthProvider } from '../src/auth/components/auth-provider'
import { SESSION_STORAGE_KEY } from '../src/auth/constants/session-storage'
import { App } from '../src/app'

describe('App', () => {
  beforeEach(() => {
    sessionStorage.setItem(SESSION_STORAGE_KEY, JSON.stringify({ memberships: [{ companyPublicId: 'c-acme', companyName: 'Acme', role: 0 }], activeCompanyPublicId: 'c-acme' }))
  })

  afterEach(() => vi.unstubAllGlobals())

  it('redirects to the panel and renders the layout chrome when authenticated', async () => {
    mockApi([
      { match: (u) => u.endsWith('/api/companies/c-acme'), body: { publicId: 'c-acme', name: 'Acme', countryCode: 'MX', isActive: true } },
      { match: (u) => u.includes('/accounting-periods'), body: paged([]) },
    ])
    render(
      <MemoryRouter initialEntries={['/']}>
        <AuthProvider>
          <App />
        </AuthProvider>
      </MemoryRouter>,
    )

    expect(screen.getByRole('heading', { name: 'Panel financiero' })).toBeInTheDocument()
    await waitFor(() => expect(screen.getAllByRole('link', { name: 'Pólizas' }).length).toBeGreaterThan(0))
  })

  it('redirects to login when there is no session', async () => {
    sessionStorage.clear()

    render(
      <MemoryRouter initialEntries={['/panel']}>
        <AuthProvider>
          <App />
        </AuthProvider>
      </MemoryRouter>,
    )

    // Sin nada guardado se pregunta al API por la cookie; sin sesión (aquí, sin servidor) termina en el login.
    expect(await screen.findByRole('heading', { name: 'Iniciar sesión' })).toBeInTheDocument()
  })
})
