import type { ApiError } from '../http'

export type ApiCatalogState<T> = {
  /** Todos los registros del catálogo; vacío mientras carga o si alguna página falló. */
  items: T[]
  loading: boolean
  error: ApiError | null
  reload: () => void
}
