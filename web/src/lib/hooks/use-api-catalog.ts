import { useCallback, useEffect, useState } from 'react'
import { useAuth } from '../../auth/hooks/use-auth'
import { ApiError, NETWORK_ERROR_MESSAGE, getJson } from '../http'
import type { ApiCatalogState } from '../types/api-catalog-state'
import type { ApiQueryOptions } from '../types/api-query-options'
import type { PagedResult } from '../types/paged-result'
import { buildPath } from '../utils/build-path'

/** Máximo que el API entrega por página (D-02). */
export const CATALOG_FETCH_PAGE_SIZE = 100

type CatalogResult<T> = { key: string; items: T[]; error: ApiError | null }

/**
 * Catálogo completo para un selector de captura: pide la primera página al máximo del contrato y, si hay más, las
 * demás en paralelo. Todo o nada: si una página falla no se ofrece un catálogo incompleto, se devuelve el error
 * para que la pantalla lo avise y ofrezca reintentar. `path` es relativo a la empresa activa salvo con `global`.
 */
export const useApiCatalog = <T,>(
  path: string | null,
  params: Record<string, string | number | null | undefined> = {},
  options: ApiQueryOptions = {},
): ApiCatalogState<T> => {
  const { accessToken, activeCompany } = useAuth()
  const [result, setResult] = useState<CatalogResult<T> | null>(null)
  const [reloadToken, setReloadToken] = useState(0)

  const companyPublicId = activeCompany?.companyPublicId
  const basePath =
    path === null || !accessToken ? null : options.global ? path : companyPublicId ? `/companies/${companyPublicId}${path}` : null
  const paramsKey = JSON.stringify(params)
  const key = basePath === null ? null : `${basePath}|${paramsKey}|${reloadToken}`

  useEffect(() => {
    if (basePath === null || key === null || !accessToken) return
    const controller = new AbortController()
    const query = JSON.parse(paramsKey) as Record<string, string | number | null | undefined>
    const pageUrl = (page: number) => buildPath(basePath, { ...query, page, pageSize: CATALOG_FETCH_PAGE_SIZE })

    const load = async (): Promise<T[]> => {
      const first = await getJson<PagedResult<T>>(pageUrl(1), accessToken, controller.signal)
      const rest = await Promise.all(
        Array.from({ length: Math.max(0, first.totalPages - 1) }, (_, i) =>
          getJson<PagedResult<T>>(pageUrl(i + 2), accessToken, controller.signal),
        ),
      )
      return [first, ...rest].flatMap((p) => p.items)
    }

    load()
      .then((items) => {
        if (!controller.signal.aborted) setResult({ key, items, error: null })
      })
      .catch((err: unknown) => {
        if (controller.signal.aborted) return
        const error = err instanceof ApiError ? err : new ApiError(0, NETWORK_ERROR_MESSAGE)
        setResult({ key, items: [], error })
      })

    return () => controller.abort()
  }, [basePath, paramsKey, key, accessToken])

  const reload = useCallback(() => setReloadToken((n) => n + 1), [])

  const current = result !== null && result.key === key ? result : null
  const loading = key !== null && current === null
  return { items: current?.items ?? [], loading, error: current?.error ?? null, reload }
}
