import { SESSION_STORAGE_KEY } from '../constants/session-storage'
import type { Session } from '../types/auth'

export const readStoredSession = (): Session | null => {
  const raw = sessionStorage.getItem(SESSION_STORAGE_KEY)
  if (!raw) return null
  try {
    // Sesiones guardadas antes de la cookie HttpOnly traen `accessToken`: se descarta, ya no se usa.
    const { accessToken: _legacyToken, ...session } = JSON.parse(raw) as Session & { accessToken?: unknown }
    // Sesiones guardadas antes de existir la empresa activa no traen el campo.
    return { ...session, activeCompanyPublicId: session.activeCompanyPublicId ?? null }
  } catch {
    return null
  }
}

export const writeStoredSession = (session: Session): void => {
  sessionStorage.setItem(SESSION_STORAGE_KEY, JSON.stringify(session))
}

export const clearStoredSession = (): void => {
  sessionStorage.removeItem(SESSION_STORAGE_KEY)
}
