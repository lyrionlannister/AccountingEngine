/** Sobre de los listados paginados del API: page empieza en 1, pageSize máximo 100. */
export type PagedResult<T> = {
  items: T[]
  page: number
  pageSize: number
  totalItems: number
  totalPages: number
}
