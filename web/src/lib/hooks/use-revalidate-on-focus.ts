import { useEffect, useRef } from 'react'
import { STALE_AFTER_MS } from '../constants/revalidation'

/**
 * Llama a `reload` cuando la pestaña vuelve a estar visible y lo último cargado tiene más de STALE_AFTER_MS. Así una
 * pantalla que quedó abierta no muestra cifras viejas cuando alguien más contabilizó o cerró un período.
 */
export const useRevalidateOnFocus = (reload: () => void, loadedAt: number | null, enabled: boolean) => {
  const latest = useRef({ reload, loadedAt, enabled })
  useEffect(() => {
    latest.current = { reload, loadedAt, enabled }
  }, [reload, loadedAt, enabled])

  useEffect(() => {
    const onVisible = () => {
      const { reload: fn, loadedAt: at, enabled: on } = latest.current
      if (document.visibilityState !== 'visible' || !on || at === null) return
      if (Date.now() - at > STALE_AFTER_MS) fn()
    }
    document.addEventListener('visibilitychange', onVisible)
    window.addEventListener('focus', onVisible)
    return () => {
      document.removeEventListener('visibilitychange', onVisible)
      window.removeEventListener('focus', onVisible)
    }
  }, [])
}
