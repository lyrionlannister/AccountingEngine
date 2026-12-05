import { act, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { App } from '../../src/app'
import { AuthProvider } from '../../src/auth/components/auth-provider'
import { SESSION_STORAGE_KEY } from '../../src/auth/constants/session-storage'
import { getJson } from '../../src/lib/http'

describe('Sesión vencida', () => {
  beforeEach(() => {
    sessionStorage.setItem(SESSION_STORAGE_KEY, JSON.stringify({ accessToken: 'expired', memberships: [{ companyPublicId: 'c-acme', companyName: 'Acme', role: 0 }], activeCompanyPublicId: 'c-acme' }))
  })

  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('un 401 en una petición autenticada limpia la sesión y lleva al login', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(JSON.stringify({ title: 'No autorizado' }), { status: 401 })))

    render(
      <MemoryRouter initialEntries={['/panel']}>
        <AuthProvider>
          <App />
        </AuthProvider>
      </MemoryRouter>,
    )

    await act(async () => {
      await getJson('/companies', 'expired').catch(() => undefined)
    })

    await waitFor(() => expect(screen.getByRole('heading', { name: 'Iniciar sesión' })).toBeInTheDocument())
    expect(sessionStorage.getItem(SESSION_STORAGE_KEY)).toBeNull()
  })
})
