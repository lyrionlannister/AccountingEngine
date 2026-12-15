import type { ApiError } from '../http'

export type ApiQueryState<T> = {
  data: T | null
  error: ApiError | null
  loading: boolean
  reload: () => void
  /** Cuándo se cargó lo que se muestra (ms desde epoch), o null si todavía nada. */
  loadedAt: number | null
}
