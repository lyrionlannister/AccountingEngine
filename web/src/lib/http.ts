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
  /** Petición sin sesión (login, registro, sondeo de arranque): su 401 no significa "sesión vencida". */
  anonymous?: boolean
  signal?: AbortSignal
  /** La respuesta correcta es un archivo, no JSON. Los errores se leen igual que siempre. */
  file?: boolean
  /** Recibe el nombre de archivo que el servidor puso en Content-Disposition, si vino. */
  onFileName?: (name: string | null) => void
}

let unauthorizedHandler: (() => void) | null = null

/** Tiempo máximo que se espera una respuesta antes de avisar al usuario, en milisegundos. */
export const REQUEST_TIMEOUT_MS = 30_000

export const NETWORK_ERROR_MESSAGE = 'No se pudo conectar con el servidor. Revisa tu conexión a internet e intenta de nuevo.'

export const TIMEOUT_ERROR_MESSAGE =
  'El servidor tardó demasiado en responder. Revisa tu conexión e intenta de nuevo; si ya enviaste un registro, consulta la lista antes de repetirlo.'

/** Códigos con los que un proxy o balanceador dice que el API no está disponible. */
const UNAVAILABLE_STATUSES = new Set([502, 503, 504])

export const TOO_MANY_REQUESTS_MESSAGE =
  'Se hicieron demasiados intentos seguidos desde esta conexión. Espera unos minutos antes de volver a intentar (el inicio de sesión se libera a los 15 minutos).'

export const SESSION_EXPIRED_MESSAGE = 'Tu sesión venció y no se guardó nada. Vuelve a entrar y repite la acción.'

const unexpectedResponseMessage = (status: number): string => {
  if (status === 429) return TOO_MANY_REQUESTS_MESSAGE
  return UNAVAILABLE_STATUSES.has(status)
    ? `El servidor no está disponible en este momento (código ${status}). Espera unos minutos e intenta de nuevo; si sigue, avisa a soporte.`
    : `El servidor respondió de forma inesperada (código ${status}). Intenta de nuevo en unos minutos; si el problema sigue, avisa a soporte.`
}

let lastAuthenticatedActivity: number | null = null

/**
 * Momento (ms) de la última respuesta autenticada que no fue 401. El API desliza la sesión del servidor con cada una,
 * así que de aquí sale cuánto falta para que venza por inactividad.
 */
export const getLastAuthenticatedActivity = (): number | null => lastAuthenticatedActivity

/** Para la sesión nueva (login) o para las pruebas. */
export const markAuthenticatedActivity = (at: number | null = Date.now()): void => {
  lastAuthenticatedActivity = at
}

/**
 * Registra qué hacer cuando una petición autenticada recibe 401 (token vencido o sesión revocada).
 * Una petición anónima (el login) nunca lo dispara: su 401 es "credenciales inválidas".
 */
export const setUnauthorizedHandler = (handler: (() => void) | null): void => {
  unauthorizedHandler = handler
}

/** El cuerpo como JSON; `invalid` si no se puede leer así (p. ej. la página HTML de un proxy caído). */
const parseBody = (text: string): { ok: true; data: unknown } | { ok: false } => {
  if (!text) return { ok: true, data: undefined }
  try {
    return { ok: true, data: JSON.parse(text) }
  } catch {
    return { ok: false }
  }
}

/**
 * Llama al API. Siempre falla con ApiError y un mensaje que dice qué pasó y qué hacer: sin conexión, tiempo agotado
 * (REQUEST_TIMEOUT_MS) o una respuesta que no es JSON. La única excepción es la cancelación pedida por quien llama
 * (`signal`), que se propaga tal cual para que nadie la muestre como error.
 */
const request = async <TResponse>(method: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE', path: string, options: RequestOptions): Promise<TResponse> => {
  // El JWT viaja solo en la cookie HttpOnly que puso el login: este código nunca lo ve.
  const headers: Record<string, string> = { 'Content-Type': 'application/json' }
  const authenticated = !options.anonymous

  const controller = new AbortController()
  let timedOut = false
  const timer = setTimeout(() => {
    timedOut = true
    controller.abort()
  }, REQUEST_TIMEOUT_MS)
  const onCallerAbort = () => controller.abort()
  if (options.signal?.aborted) controller.abort()
  options.signal?.addEventListener('abort', onCallerAbort)

  try {
    let response: Response
    let text = ''
    let file: Blob | null = null
    try {
      response = await fetch(`/api${path}`, {
        method,
        headers,
        credentials: 'same-origin',
        body: options.body === undefined ? undefined : JSON.stringify(options.body),
        signal: controller.signal,
      })
      if (options.file && response.ok) {
        options.onFileName?.(fileNameFromDisposition(response.headers.get('Content-Disposition')))
        file = await response.blob()
      }
      else if (response.status !== 204) text = await response.text()
    } catch (err) {
      if (timedOut) throw new ApiError(0, TIMEOUT_ERROR_MESSAGE)
      if (options.signal?.aborted) throw err
      throw new ApiError(0, NETWORK_ERROR_MESSAGE)
    }

    if (authenticated && response.status !== 401) lastAuthenticatedActivity = Date.now()
    if (response.status === 204) return undefined as TResponse
    if (file) return file as TResponse

    const parsed = parseBody(text)

    if (!response.ok) {
      if (response.status === 401 && authenticated) {
        unauthorizedHandler?.()
        throw new ApiError(401, SESSION_EXPIRED_MESSAGE)
      }
      if (!parsed.ok) throw new ApiError(response.status, unexpectedResponseMessage(response.status))

      const problem = parsed.data as ProblemDetails | undefined
      // Sin detalle ni título (p. ej. el 429 del limitador, que llega vacío) se explica por el código.
      if (!problem?.detail && !problem?.title) throw new ApiError(response.status, unexpectedResponseMessage(response.status))
      throw new ApiError(response.status, problem.detail ?? problem.title ?? '', problem.errors ?? {})
    }

    if (!parsed.ok) throw new ApiError(response.status, unexpectedResponseMessage(response.status))
    return parsed.data as TResponse
  } finally {
    clearTimeout(timer)
    options.signal?.removeEventListener('abort', onCallerAbort)
  }
}

export const getJson = <TResponse>(path: string, signal?: AbortSignal, options: { anonymous?: boolean } = {}): Promise<TResponse> =>
  request<TResponse>('GET', path, { signal, anonymous: options.anonymous })

export const postJson = <TResponse>(path: string, body?: unknown, options: { anonymous?: boolean } = {}): Promise<TResponse> =>
  request<TResponse>('POST', path, { body, anonymous: options.anonymous })

export const putJson = <TResponse>(path: string, body?: unknown): Promise<TResponse> =>
  request<TResponse>('PUT', path, { body })

export const patchJson = <TResponse>(path: string, body?: unknown): Promise<TResponse> =>
  request<TResponse>('PATCH', path, { body })

export const deleteJson = <TResponse>(path: string): Promise<TResponse> => request<TResponse>('DELETE', path, {})

export const getFile = (path: string): Promise<Blob> => request<Blob>('GET', path, { file: true })

/** Nombre seguro de Content-Disposition (filename* RFC 5987 o filename simple); null si no vino o es inseguro. */
export const fileNameFromDisposition = (header: string | null): string | null => {
  if (!header) return null
  const encoded = /filename\*=UTF-8''([^;]+)/i.exec(header)?.[1]
  const plain = /filename="?([^";]+)"?/i.exec(header)?.[1]
  let name = plain ?? null
  if (encoded) {
    try {
      name = decodeURIComponent(encoded)
    } catch {
      name = plain ?? null
    }
  }
  if (!name) return null
  // Solo el nombre final, sin rutas ni caracteres de control: el servidor ya lo sanea, esto es la segunda barrera.
  const base = name.split(/[\\/]/).pop()?.trim() ?? ''
  const hasControl = [...base].some((c) => c.charCodeAt(0) < 32)
  return base && !hasControl ? base : null
}

/** Descarga autenticada (cookie de sesión) que conserva el nombre de archivo del servidor. */
export const getDownload = async (path: string): Promise<{ file: Blob; name: string | null }> => {
  let name: string | null = null
  const file = await request<Blob>('GET', path, { file: true, onFileName: (value) => (name = value) })
  return { file, name }
}

export const firstFieldError = (fieldErrors: Record<string, string[]>, field: string): string | undefined => {
  const key = Object.keys(fieldErrors).find((k) => k.toLowerCase() === field.toLowerCase())
  return key ? fieldErrors[key][0] : undefined
}
