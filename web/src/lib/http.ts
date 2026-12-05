export class ApiError extends Error {
  readonly status: number
  readonly fieldErrors: Record<string, string[]>

  constructor(status: number, message: string, fieldErrors: Record<string, string[]> = {}) {
    super(message)
    this.status = status
    this.fieldErrors = fieldErrors
  }
}

type ProblemDetails = {
  title?: string
  detail?: string
  errors?: Record<string, string[]>
}

type RequestOptions = {
  body?: unknown
  accessToken?: string
  signal?: AbortSignal
}

let unauthorizedHandler: (() => void) | null = null

/**
 * Registra qué hacer cuando una petición autenticada recibe 401 (token vencido o sesión revocada).
 * Una petición sin token (el login) nunca lo dispara: su 401 es "credenciales inválidas".
 */
export const setUnauthorizedHandler = (handler: (() => void) | null): void => {
  unauthorizedHandler = handler
}

const request = async <TResponse>(method: 'GET' | 'POST', path: string, options: RequestOptions): Promise<TResponse> => {
  const headers: Record<string, string> = { 'Content-Type': 'application/json' }
  if (options.accessToken) headers.Authorization = `Bearer ${options.accessToken}`

  const response = await fetch(`/api${path}`, {
    method,
    headers,
    body: options.body === undefined ? undefined : JSON.stringify(options.body),
    signal: options.signal,
  })

  if (response.status === 204) return undefined as TResponse

  const text = await response.text()
  const data = text ? JSON.parse(text) : undefined

  if (!response.ok) {
    if (response.status === 401 && options.accessToken) unauthorizedHandler?.()

    const problem = data as ProblemDetails | undefined
    throw new ApiError(
      response.status,
      problem?.detail ?? problem?.title ?? 'Ocurrió un error inesperado. Intenta de nuevo.',
      problem?.errors ?? {},
    )
  }

  return data as TResponse
}

export const getJson = <TResponse>(path: string, accessToken: string, signal?: AbortSignal): Promise<TResponse> =>
  request<TResponse>('GET', path, { accessToken, signal })

export const postJson = <TResponse>(path: string, body?: unknown, accessToken?: string): Promise<TResponse> =>
  request<TResponse>('POST', path, { body, accessToken })

export const firstFieldError = (fieldErrors: Record<string, string[]>, field: string): string | undefined => {
  const key = Object.keys(fieldErrors).find((k) => k.toLowerCase() === field.toLowerCase())
  return key ? fieldErrors[key][0] : undefined
}
