import { useCallback, useEffect, useState } from 'react'
import { useAuth } from '../../auth/hooks/use-auth'
import { ApiError, NETWORK_ERROR_MESSAGE, getJson } from '../http'
import type { ApiQueryOptions } from '../types/api-query-options'
import type { ApiQueryResult } from '../types/api-query-result'
import type { ApiQueryState } from '../types/api-query-state'
import { useRevalidateOnFocus } from './use-revalidate-on-focus'

/**
 * GET con el token y la empresa activa de la sesión. `path` es relativo a `/companies/{empresa activa}`
 * salvo que `global` sea true; con `path` null no pide nada. Aborta la petición al desmontar o al cambiar
 * de ruta, así una respuesta tardía nunca pisa el estado de otra pantalla o de otra empresa.
 */
export const useApiQuery = <T,>(path: string | null, options: ApiQueryOptions = {}): ApiQueryState<T> => {
  const { activeCompany, sessionExpired } = useAuth()
  const [result, setResult] = useState<ApiQueryResult<T> | null>(null)
  const [reloadToken, setReloadToken] = useState(0)

  const companyPublicId = activeCompany?.companyPublicId
  const fullPath =
    path === null ? null : options.global ? path : companyPublicId ? `/companies/${companyPublicId}${path}` : null

  useEffect(() => {
    // Con la sesión vencida no se consulta; al volver a entrar se repite la consulta.
    if (fullPath === null || sessionExpired) return

    const controller = new AbortController()
    getJson<T>(fullPath, controller.signal)
      .then((data) => {
        if (!controller.signal.aborted) setResult({ path: fullPath, reloadToken, data, error: null, loadedAt: Date.now() })
      })
      .catch((err: unknown) => {
        if (controller.signal.aborted) return
        const error = err instanceof ApiError ? err : new ApiError(0, NETWORK_ERROR_MESSAGE)
        setResult({ path: fullPath, reloadToken, data: null, error, loadedAt: Date.now() })
      })

    return () => controller.abort()
  }, [fullPath, sessionExpired, reloadToken])

  const reload = useCallback(() => setReloadToken((n) => n + 1), [])

  // Solo vale el resultado de la ruta actual; en una recarga se conservan los datos mientras llega la respuesta,
  // pero no el error: al reintentar, el aviso anterior desaparece y se ve que se está cargando de nuevo.
  const current = result !== null && result.path === fullPath ? result : null
  const loading = fullPath !== null && (current === null || current.reloadToken !== reloadToken)

  useRevalidateOnFocus(reload, current?.loadedAt ?? null, !loading)

  return { data: current?.data ?? null, error: loading ? null : (current?.error ?? null), loading, reload, loadedAt: current?.loadedAt ?? null }
}
