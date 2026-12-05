import { render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { beforeEach, describe, expect, it } from 'vitest'
import { AuthProvider } from '../src/auth/components/auth-provider'
import { SESSION_STORAGE_KEY } from '../src/auth/constants/session-storage'
import { App } from '../src/app'

describe('App', () => {
  beforeEach(() => {
    sessionStorage.setItem(SESSION_STORAGE_KEY, JSON.stringify({ accessToken: 'token', memberships: [{ companyPublicId: 'c-acme', companyName: 'Acme', role: 0 }], activeCompanyPublicId: 'c-acme' }))
  })

  it('redirects to the panel and renders the layout chrome when authenticated', () => {
    render(
      <MemoryRouter initialEntries={['/']}>
        <AuthProvider>
          <App />
        </AuthProvider>
      </MemoryRouter>,
    )

    expect(screen.getByRole('heading', { name: 'Panel financiero' })).toBeInTheDocument()
    expect(screen.getAllByRole('link', { name: 'Pólizas' }).length).toBeGreaterThan(0)
  })

  it('redirects to login when there is no session', () => {
    sessionStorage.clear()

    render(
      <MemoryRouter initialEntries={['/panel']}>
        <AuthProvider>
          <App />
        </AuthProvider>
      </MemoryRouter>,
    )

    expect(screen.getByRole('heading', { name: 'Iniciar sesión' })).toBeInTheDocument()
  })
})
