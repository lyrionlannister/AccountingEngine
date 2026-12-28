import type { TurnstileApi } from '../types/turnstile'

const SCRIPT_URL = 'https://challenges.cloudflare.com/turnstile/v0/api.js?render=explicit'

let loading: Promise<TurnstileApi> | null = null

/** Clave pública del sitio; vacía si la verificación no está configurada en este despliegue. */
export const turnstileSiteKey = (): string => import.meta.env.VITE_TURNSTILE_SITE_KEY ?? ''

/** Carga el script de Cloudflare una sola vez; si falla, el siguiente intento lo vuelve a pedir. */
export const loadTurnstile = (): Promise<TurnstileApi> => {
  if (window.turnstile) return Promise.resolve(window.turnstile)
  loading ??= new Promise<TurnstileApi>((resolve, reject) => {
    const script = document.createElement('script')
    script.src = SCRIPT_URL
    script.async = true
    const fail = () => {
      loading = null
      script.remove()
      reject(new Error('No se pudo cargar la verificación de seguridad.'))
    }
    script.onload = () => (window.turnstile ? resolve(window.turnstile) : fail())
    script.onerror = fail
    document.head.appendChild(script)
  })
  return loading
}
