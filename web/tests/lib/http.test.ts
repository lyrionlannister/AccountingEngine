import { afterEach, describe, expect, it, vi } from 'vitest'
import { ApiError, getJson, postJson, setUnauthorizedHandler } from '../../src/lib/http'

const json = (status: number, body: unknown) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })

describe('http', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    setUnauthorizedHandler(null)
  })

  it('getJson sends the bearer token and returns the parsed body', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(json(200, { items: [] })))

    const result = await getJson<{ items: unknown[] }>('/companies', 'token-1')

    expect(result).toEqual({ items: [] })
    expect(fetch).toHaveBeenCalledWith(
      '/api/companies',
      expect.objectContaining({ method: 'GET', headers: expect.objectContaining({ Authorization: 'Bearer token-1' }) }),
    )
  })

  it('a 401 on an authenticated request calls the unauthorized handler and throws', async () => {
    vi.stubGlobal('fetch', vi.fn().mockImplementation(async () => json(401, { title: 'No autorizado' })))
    const handler = vi.fn()
    setUnauthorizedHandler(handler)

    await expect(getJson('/companies', 'expired')).rejects.toBeInstanceOf(ApiError)
    await expect(postJson('/companies/x/accounts', {}, 'expired')).rejects.toMatchObject({ status: 401 })
    expect(handler).toHaveBeenCalledTimes(2)
  })

  it('a 401 without token (failed login) does not call the handler', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(json(401, { detail: 'Credenciales inválidas.' })))
    const handler = vi.fn()
    setUnauthorizedHandler(handler)

    await expect(postJson('/auth/login', { email: 'a', password: 'b' })).rejects.toMatchObject({
      status: 401,
      message: 'Credenciales inválidas.',
    })
    expect(handler).not.toHaveBeenCalled()
  })

  it('a 403 does not call the handler and propagates the backend detail', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(json(403, { title: 'Rol insuficiente', detail: 'Tu rol no permite esto.' })))
    const handler = vi.fn()
    setUnauthorizedHandler(handler)

    await expect(postJson('/companies/x/accounts', {}, 'token-1')).rejects.toMatchObject({
      status: 403,
      message: 'Tu rol no permite esto.',
    })
    expect(handler).not.toHaveBeenCalled()
  })

  it('a 204 resolves to undefined', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(null, { status: 204 })))

    await expect(postJson('/auth/logout', undefined, 'token-1')).resolves.toBeUndefined()
  })

  it('getJson forwards the abort signal', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(json(200, {})))
    const controller = new AbortController()

    await getJson('/companies', 'token-1', controller.signal)

    expect(fetch).toHaveBeenCalledWith('/api/companies', expect.objectContaining({ signal: controller.signal }))
  })
})
