import { IDLE_TIMEOUT_MS, IDLE_WARNING_MS, TOKEN_WARNING_MS } from '../constants/session-timing'

export type SessionWarning =
  | { kind: 'none' }
  | { kind: 'expired' }
  | { kind: 'token'; at: number }
  | { kind: 'idle'; at: number }

/**
 * Qué decirle al usuario sobre su sesión en `now`: nada, que el token vence pronto (hora fija, no se renueva), que
 * vence por inactividad (se evita con cualquier petición) o que ya venció.
 */
export const sessionWarning = (now: number, tokenExpSeconds: number | null, lastActivity: number | null): SessionWarning => {
  const tokenExpiresAt = tokenExpSeconds === null ? null : tokenExpSeconds * 1000
  if (tokenExpiresAt !== null && now >= tokenExpiresAt) return { kind: 'expired' }
  const idleExpiresAt = lastActivity === null ? null : lastActivity + IDLE_TIMEOUT_MS
  if (idleExpiresAt !== null && now >= idleExpiresAt) return { kind: 'expired' }
  if (tokenExpiresAt !== null && tokenExpiresAt - now <= TOKEN_WARNING_MS) return { kind: 'token', at: tokenExpiresAt }
  if (lastActivity !== null && now - lastActivity >= IDLE_WARNING_MS) return { kind: 'idle', at: idleExpiresAt! }
  return { kind: 'none' }
}
