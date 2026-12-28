/** El API cierra la sesión tras 30 minutos sin peticiones (ventana deslizante del módulo Auth). */
export const IDLE_TIMEOUT_MS = 30 * 60_000

/** Se avisa de la inactividad cuando faltan 5 minutos. */
export const IDLE_WARNING_MS = 25 * 60_000

/** El token dura una hora sin renovación: se avisa 5 minutos antes de que venza. */
export const TOKEN_WARNING_MS = 5 * 60_000

/** Cada cuánto se revisa el reloj de la sesión. */
export const SESSION_CHECK_INTERVAL_MS = 15_000

/** Espera antes de volver a abrir el canal en vivo de la sesión. */
export const SESSION_CHANNEL_RETRY_MS = 60_000
