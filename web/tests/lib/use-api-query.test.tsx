import { act, renderHook, waitFor } from '@testing-library/react'
import type { ReactNode } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { AuthProvider } from '../../src/auth/components/auth-provider'
import { SESSION_STORAGE_KEY } from '../../src/auth/constants/session-storage'
import { useApiQuery } from '../../src/lib/hooks/use-api-query'

const wrapper = ({ children }: { children: ReactNode }) => <AuthProvider>{children}</AuthProvider>

const json = (status: number, body: unknown) => new Response(JSON.stringify(body), { status })

/**
 * Stub de fetch para el hook: el AuthProvider del wrapper consulta `/auth/me` al montar; esa llamada se contesta aparte
 * (404: se ignora y la sesión guardada sigue igual) y no cuenta en `queryCalls`.
 */
const stubQueries = (impl: (url: string, init: RequestInit) => Promise<Response>) => {
  const queries = vi.fn(impl)
  vi.stubGlobal(
    'fetch',
    vi.fn((url: string, init: RequestInit) => (url.endsWith('/auth/me') ? Promise.resolve(json(404, { title: 'No encontrado' })) : queries(url, init))),
  )
  return queries
}

describe('useApiQuery', () => {
  beforeEach(() => {
    sessionStorage.setItem(
      SESSION_STORAGE_KEY,
      JSON.stringify({ memberships: [{ companyPublicId: 'c-acme', companyName: 'Acme', role: 0 }], activeCompanyPublicId: 'c-acme' }),
    )
  })

  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('pide la ruta dentro de la empresa activa con la cookie de sesión y devuelve los datos', async () => {
    const queries = stubQueries(async () => json(200, { items: [1] }))

    const { result } = renderHook(() => useApiQuery<{ items: number[] }>('/accounts?page=1'), { wrapper })

    expect(result.current.loading).toBe(true)
    await waitFor(() => expect(result.current.data).toEqual({ items: [1] }))
    expect(result.current.loading).toBe(false)
    expect(result.current.error).toBeNull()
    expect(queries).toHaveBeenCalledWith('/api/companies/c-acme/accounts?page=1', expect.objectContaining({ credentials: 'same-origin' }))
  })

  it('con ruta null no pide nada', () => {
    const queries = stubQueries(async () => json(200, {}))

    const { result } = renderHook(() => useApiQuery(null), { wrapper })

    expect(queries).not.toHaveBeenCalled()
    expect(result.current.loading).toBe(false)
  })

  it('expone el error del backend', async () => {
    stubQueries(async () => json(404, { title: 'Período contable no encontrado' }))

    const { result } = renderHook(() => useApiQuery('/trial-balance?period=x'), { wrapper })

    await waitFor(() => expect(result.current.error?.message).toBe('Período contable no encontrado'))
    expect(result.current.data).toBeNull()
  })

  it('reload vuelve a pedir los datos', async () => {
    const queries = stubQueries(async () => json(200, { n: 1 }))
    const { result } = renderHook(() => useApiQuery('/accounts'), { wrapper })
    await waitFor(() => expect(result.current.data).not.toBeNull())

    act(() => result.current.reload())

    await waitFor(() => expect(queries).toHaveBeenCalledTimes(2))
  })

  it('aborta la petición al desmontar y no actualiza el estado después', async () => {
    let signal: AbortSignal | undefined
    stubQueries((_url, init) => {
      signal = init.signal ?? undefined
      return new Promise(() => undefined)
    })
    const errorSpy = vi.spyOn(console, 'error').mockImplementation(() => undefined)

    const { unmount } = renderHook(() => useApiQuery('/accounts'), { wrapper })
    await waitFor(() => expect(signal).toBeDefined())
    unmount()

    expect(signal!.aborted).toBe(true)
    expect(errorSpy).not.toHaveBeenCalled()
    errorSpy.mockRestore()
  })

  it('al reintentar, el error anterior desaparece mientras se vuelve a pedir', async () => {
    let resolveRetry: (r: Response) => void = () => {}
    let attempt = 0
    stubQueries(() => {
      attempt += 1
      return attempt === 1 ? Promise.resolve(json(500, { title: 'Falló' })) : new Promise<Response>((resolve) => (resolveRetry = resolve))
    })

    const { result } = renderHook(() => useApiQuery<{ items: number[] }>('/accounts'), { wrapper })
    await waitFor(() => expect(result.current.error?.message).toBe('Falló'))

    act(() => result.current.reload())

    expect(result.current.error).toBeNull()
    expect(result.current.loading).toBe(true)
    await act(async () => resolveRetry(json(200, { items: [2] })))
    await waitFor(() => expect(result.current.data).toEqual({ items: [2] }))
  })
})

