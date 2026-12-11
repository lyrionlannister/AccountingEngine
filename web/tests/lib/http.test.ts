import { afterEach, describe, expect, it, vi } from 'vitest'
import {
  ApiError,
  NETWORK_ERROR_MESSAGE,
  REQUEST_TIMEOUT_MS,
  SESSION_EXPIRED_MESSAGE,
  TIMEOUT_ERROR_MESSAGE,
  TOO_MANY_REQUESTS_MESSAGE,
  getJson,
  postJson,
  setUnauthorizedHandler,
} from '../../src/lib/http'

const json = (status: number, body: unknown) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })

describe('http', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    setUnauthorizedHandler(null)
  })

  it('getJson sends the session cookie, never an Authorization header, and returns the parsed body', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(json(200, { items: [] })))

    const result = await getJson<{ items: unknown[] }>('/companies')

    expect(result).toEqual({ items: [] })
    expect(fetch).toHaveBeenCalledWith('/api/companies', expect.objectContaining({ method: 'GET', credentials: 'same-origin' }))
    const init = vi.mocked(fetch).mock.calls[0][1] as RequestInit
    expect(init.headers).not.toHaveProperty('Authorization')
  })

  it('a 401 on an authenticated request calls the unauthorized handler and throws', async () => {
    vi.stubGlobal('fetch', vi.fn().mockImplementation(async () => json(401, { title: 'No autorizado' })))
    const handler = vi.fn()
    setUnauthorizedHandler(handler)

    await expect(getJson('/companies')).rejects.toBeInstanceOf(ApiError)
    await expect(postJson('/companies/x/accounts', {})).rejects.toMatchObject({ status: 401, message: SESSION_EXPIRED_MESSAGE })
    expect(handler).toHaveBeenCalledTimes(2)
  })

  it('a 401 on an anonymous request (failed login) does not call the handler', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(json(401, { detail: 'Credenciales inválidas.' })))
    const handler = vi.fn()
    setUnauthorizedHandler(handler)

    await expect(postJson('/auth/login', { email: 'a', password: 'b' }, { anonymous: true })).rejects.toMatchObject({
      status: 401,
      message: 'Credenciales inválidas.',
    })
    expect(handler).not.toHaveBeenCalled()
  })

  it('a 403 does not call the handler and propagates the backend detail', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(json(403, { title: 'Rol insuficiente', detail: 'Tu rol no permite esto.' })))
    const handler = vi.fn()
    setUnauthorizedHandler(handler)

    await expect(postJson('/companies/x/accounts', {})).rejects.toMatchObject({
      status: 403,
      message: 'Tu rol no permite esto.',
    })
    expect(handler).not.toHaveBeenCalled()
  })

  it('a 204 resolves to undefined', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(null, { status: 204 })))

    await expect(postJson('/auth/logout')).resolves.toBeUndefined()
  })

  it('cancelar desde quien llama aborta la petición y no se reporta como error del servidor', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockImplementation(
        (_url: string, init: RequestInit) =>
          new Promise((_resolve, reject) => init.signal!.addEventListener('abort', () => reject(new DOMException('Aborted', 'AbortError')))),
      ),
    )
    const controller = new AbortController()

    const pending = getJson('/companies', controller.signal)
    controller.abort()

    await expect(pending).rejects.toMatchObject({ name: 'AbortError' })
  })

  it('sin conexión falla con un mensaje que dice qué pasó y qué hacer', async () => {
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new TypeError('Failed to fetch')))

    await expect(getJson('/companies')).rejects.toMatchObject({ status: 0, message: NETWORK_ERROR_MESSAGE })
  })

  it('si el servidor no responde a tiempo, aborta y lo dice', async () => {
    vi.useFakeTimers()
    try {
      vi.stubGlobal(
        'fetch',
        vi.fn().mockImplementation(
          (_url: string, init: RequestInit) =>
            new Promise((_resolve, reject) => init.signal!.addEventListener('abort', () => reject(new DOMException('Aborted', 'AbortError')))),
        ),
      )

      const pending = postJson('/companies/x/journal-entries', {})
      const assertion = expect(pending).rejects.toMatchObject({ status: 0, message: TIMEOUT_ERROR_MESSAGE })
      await vi.advanceTimersByTimeAsync(REQUEST_TIMEOUT_MS)
      await assertion
    } finally {
      vi.useRealTimers()
    }
  })

  it('un error que no es JSON (la página HTML de un proxy) se explica en vez de romper', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response('<html><body>502 Bad Gateway</body></html>', { status: 502 })))

    const error = await getJson('/companies').catch((e: unknown) => e)

    expect(error).toBeInstanceOf(ApiError)
    expect(error).toMatchObject({ status: 502 })
    expect((error as ApiError).message).toMatch(/no está disponible en este momento \(código 502\)\. Espera unos minutos e intenta de nuevo/)
  })

  it('una respuesta exitosa que no es JSON también se explica', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response('<!doctype html><html></html>', { status: 200 })))

    await expect(getJson('/companies')).rejects.toMatchObject({ status: 200, message: expect.stringMatching(/código 200/) })
  })

  it('un 5xx sin cuerpo (el proxy no llega al API) también dice qué pasó', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(null, { status: 503 })))

    await expect(getJson('/companies')).rejects.toMatchObject({ status: 503, message: expect.stringMatching(/código 503/) })
  })

  it('el 429 vacío del limitador de inicio de sesión pide esperar en vez de "intenta de nuevo"', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(null, { status: 429 })))

    await expect(postJson('/auth/login', { email: 'a@b.mx', password: 'x' })).rejects.toMatchObject({
      status: 429,
      message: TOO_MANY_REQUESTS_MESSAGE,
    })
  })
})
