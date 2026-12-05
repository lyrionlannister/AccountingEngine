/** Sobre de los listados paginados del API (D-02): page empieza en 1, pageSize máximo 100. */
export type PagedResult<T> = {
  items: T[]
  page: number
  pageSize: number
  totalItems: number
  totalPages: number
}
