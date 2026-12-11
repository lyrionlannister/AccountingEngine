import { fireEvent, render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { vi } from 'vitest'
import { App } from '../../src/app'
import { AuthProvider } from '../../src/auth/components/auth-provider'
import { SESSION_STORAGE_KEY } from '../../src/auth/constants/session-storage'

export const COMPANY_ID = 'c-acme'

/** Sesión con una empresa activa (rol Admin por defecto) y la app montada en `path`. */
export const renderAppAt = (path: string, role = 0) => {
  sessionStorage.setItem(
    SESSION_STORAGE_KEY,
    JSON.stringify({
      accessToken: 'token-1',
      memberships: [{ companyPublicId: COMPANY_ID, companyName: 'Acme SA de CV', role }],
      activeCompanyPublicId: COMPANY_ID,
    }),
  )
  return render(
    <MemoryRouter initialEntries={[path]}>
      <AuthProvider>
        <App />
      </AuthProvider>
    </MemoryRouter>,
  )
}

type Route = { match: (url: string) => boolean; status?: number; body: unknown }

/** fetch mockeado por ruta: la primera regla cuyo `match` acepta la URL responde. Sin regla → 404. */
export const mockApi = (routes: Route[]) => {
  const fetchMock = vi.fn().mockImplementation(async (url: string) => {
    const route = routes.find((r) => r.match(url))
    if (!route) return new Response(JSON.stringify({ title: 'No encontrado' }), { status: 404 })
    return new Response(JSON.stringify(route.body), { status: route.status ?? 200 })
  })
  vi.stubGlobal('fetch', fetchMock)
  return fetchMock
}

export const paged = <T,>(items: T[], totalItems = items.length, page = 1, pageSize = 50) => ({
  items,
  page,
  pageSize,
  totalItems,
  totalPages: Math.ceil(totalItems / pageSize),
})

export const calledUrls = (fetchMock: ReturnType<typeof vi.fn>) => fetchMock.mock.calls.map((c) => String(c[0]))

/** Rutas de consulta individual de cuentas (`/accounts/{id}`), que la captura usa para revalidarlas al enviar. */
export const accountRoutes = (accounts: { publicId: string }[]) =>
  accounts.map((a) => ({ match: (u: string) => u.endsWith(`/accounts/${a.publicId}`), body: a }))

/** Elige una opción de un selector con búsqueda: escribe `search` y hace clic en la opción `optionName`. */
export const chooseOption = async (comboboxLabel: string, optionName: string, search = optionName) => {
  const input = screen.getByRole('combobox', { name: comboboxLabel })
  fireEvent.focus(input)
  fireEvent.change(input, { target: { value: search } })
  fireEvent.click(await screen.findByRole('option', { name: optionName }))
}
