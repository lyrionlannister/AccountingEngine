import type { ApiError } from '../http'

export type ApiCatalogState<T> = {
  /** Todos los registros del catálogo; vacío en la primera carga o si alguna página falló. En una recarga se conservan. */
  items: T[]
  loading: boolean
  error: ApiError | null
  reload: () => void
  loadedAt: number | null
}
