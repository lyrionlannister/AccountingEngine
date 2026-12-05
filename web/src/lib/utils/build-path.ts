/** Ruta con query string, omitiendo los parámetros vacíos para no mandar filtros que el usuario no eligió. */
export const buildPath = (path: string, params: Record<string, string | number | null | undefined>): string => {
  const search = new URLSearchParams()
  for (const [key, value] of Object.entries(params)) {
    if (value !== null && value !== undefined && value !== '') search.set(key, String(value))
  }
  const query = search.toString()
  return query ? `${path}?${query}` : path
}
