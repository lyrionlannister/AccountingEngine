import { act, renderHook, waitFor } from '@testing-library/react'
import type { ReactNode } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { AuthProvider } from '../../src/auth/components/auth-provider'
import { SESSION_STORAGE_KEY } from '../../src/auth/constants/session-storage'
import { useApiQuery } from '../../src/lib/hooks/use-api-query'

const wrapper = ({ children }: { children: ReactNode }) => <AuthProvider>{children}</AuthProvider>

const json = (status: number, body: unknown) => new Response(JSON.stringify(body), { status })

describe('useApiQuery', () => {
  beforeEach(() => {
    sessionStorage.setItem(
      SESSION_STORAGE_KEY,
      JSON.stringify({ accessToken: 'token-1', memberships: [{ companyPublicId: 'c-acme', companyName: 'Acme', role: 0 }], activeCompanyPublicId: 'c-acme' }),
    )
  })

  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('pide la ruta dentro de la empresa activa con el token y devuelve los datos', async () => {
    vi.stubGlobal('fetch', vi.fn().mockImplementation(async () => json(200, { items: [1] })))

    const { result } = renderHook(() => useApiQuery<{ items: number[] }>('/accounts?page=1'), { wrapper })

    expect(result.current.loading).toBe(true)
    await waitFor(() => expect(result.current.data).toEqual({ items: [1] }))
    expect(result.current.loading).toBe(false)
    expect(result.current.error).toBeNull()
    expect(fetch).toHaveBeenCalledWith(
      '/api/companies/c-acme/accounts?page=1',
      expect.objectContaining({ headers: expect.objectContaining({ Authorization: 'Bearer token-1' }) }),
    )
  })

  it('con ruta null no pide nada', () => {
    vi.stubGlobal('fetch', vi.fn())

    const { result } = renderHook(() => useApiQuery(null), { wrapper })

    expect(fetch).not.toHaveBeenCalled()
    expect(result.current.loading).toBe(false)
  })

  it('expone el error del backend', async () => {
    vi.stubGlobal('fetch', vi.fn().mockImplementation(async () => json(404, { title: 'Período contable no encontrado' })))

    const { result } = renderHook(() => useApiQuery('/trial-balance?period=x'), { wrapper })

    await waitFor(() => expect(result.current.error?.message).toBe('Período contable no encontrado'))
    expect(result.current.data).toBeNull()
  })

  it('reload vuelve a pedir los datos', async () => {
    vi.stubGlobal('fetch', vi.fn().mockImplementation(async () => json(200, { n: 1 })))
    const { result } = renderHook(() => useApiQuery('/accounts'), { wrapper })
    await waitFor(() => expect(result.current.data).not.toBeNull())

    act(() => result.current.reload())

    await waitFor(() => expect(fetch).toHaveBeenCalledTimes(2))
  })

  it('aborta la petición al desmontar y no actualiza el estado después', async () => {
    let signal: AbortSignal | undefined
    vi.stubGlobal(
      'fetch',
      vi.fn().mockImplementation((_url: string, init: RequestInit) => {
        signal = init.signal ?? undefined
        return new Promise(() => undefined)
      }),
    )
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
    vi.stubGlobal(
      'fetch',
      vi
        .fn()
        .mockImplementationOnce(async () => json(500, { title: 'Falló' }))
        .mockImplementationOnce(() => new Promise<Response>((resolve) => (resolveRetry = resolve))),
    )

    const { result } = renderHook(() => useApiQuery<{ items: number[] }>('/accounts'), { wrapper })
    await waitFor(() => expect(result.current.error?.message).toBe('Falló'))

    act(() => result.current.reload())

    expect(result.current.error).toBeNull()
    expect(result.current.loading).toBe(true)
    await act(async () => resolveRetry(json(200, { items: [2] })))
    await waitFor(() => expect(result.current.data).toEqual({ items: [2] }))
  })
})

