import { useCallback } from 'react'
import { useSearchParams } from 'react-router'

/**
 * Filtros y página en la query string, para que recargar o compartir el enlace conserve la vista.
 * Cambiar un filtro vuelve a la página 1.
 */
export const useQueryParams = () => {
  const [searchParams, setSearchParams] = useSearchParams()

  const get = useCallback((key: string): string => searchParams.get(key) ?? '', [searchParams])

  const page = Math.max(1, Number(searchParams.get('page')) || 1)

  const setFilter = useCallback(
    (key: string, value: string) => {
      setSearchParams((current) => {
        const next = new URLSearchParams(current)
        if (value) next.set(key, value)
        else next.delete(key)
        next.delete('page')
        return next
      })
    },
    [setSearchParams],
  )

  const setPage = useCallback(
    (value: number) => {
      setSearchParams((current) => {
        const next = new URLSearchParams(current)
        if (value > 1) next.set('page', String(value))
        else next.delete('page')
        return next
      })
    },
    [setSearchParams],
  )

  return { get, page, setFilter, setPage }
}
