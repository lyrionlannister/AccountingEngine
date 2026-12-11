import type { ApiError } from '../http'

/** Resultado guardado de una petición, marcado con la ruta y la recarga que lo produjeron. */
export type ApiQueryResult<T> = {
  path: string
  reloadToken: number
  data: T | null
  error: ApiError | null
  /** Cuándo llegó la respuesta (ms desde epoch). */
  loadedAt: number
}
