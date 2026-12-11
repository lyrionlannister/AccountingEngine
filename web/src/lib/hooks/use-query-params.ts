import { useCallback, useLayoutEffect, useRef } from 'react'
import { useSearchParams } from 'react-router'

/**
 * Filtros y página en la query string, para que recargar o compartir el enlace conserve la vista.
 * Cambiar un filtro vuelve a la página 1.
 *
 * Los cambios parten de lo último que se escribió, no de lo último que se pintó: la forma funcional de
 * `setSearchParams` recibe los parámetros del render anterior, y dos cambios seguidos (p. ej. "Limpiar filtros"
 * y luego una fecha) hacían que el segundo restaurara lo que el primero había quitado.
 */
export const useQueryParams = () => {
  const [searchParams, setSearchParams] = useSearchParams()
  const latest = useRef(searchParams)
  useLayoutEffect(() => {
    latest.current = searchParams
  }, [searchParams])

  const update = useCallback(
    (change: (current: URLSearchParams) => URLSearchParams) => {
      const next = change(latest.current)
      latest.current = next
      setSearchParams(next)
    },
    [setSearchParams],
  )

  const get = useCallback((key: string): string => searchParams.get(key) ?? '', [searchParams])

  const page = Math.max(1, Number(searchParams.get('page')) || 1)

  const setFilter = useCallback(
    (key: string, value: string) => {
      update((current) => {
        const next = new URLSearchParams(current)
        if (value) next.set(key, value)
        else next.delete(key)
        next.delete('page')
        return next
      })
    },
    [update],
  )

  const setPage = useCallback(
    (value: number) => {
      update((current) => {
        const next = new URLSearchParams(current)
        if (value > 1) next.set('page', String(value))
        else next.delete('page')
        return next
      })
    },
    [update],
  )

  /** Quita todos los filtros (y la página), salvo los que se piden conservar (p. ej. la pestaña). */
  const clearFilters = useCallback(
    (keep: string[] = []) => {
      update((current) => {
        const next = new URLSearchParams()
        for (const key of keep) {
          const value = current.get(key)
          if (value) next.set(key, value)
        }
        return next
      })
    },
    [update],
  )

  const hasFilters = (ignore: string[] = []) => [...searchParams.keys()].some((k) => k !== 'page' && !ignore.includes(k))

  return { get, page, setFilter, setPage, clearFilters, hasFilters }
}
