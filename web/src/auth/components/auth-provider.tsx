import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ReactNode } from 'react'
import { markAuthenticatedActivity, setUnauthorizedHandler } from '../../lib/http'
import { fetchMe, login as loginRequest, logout as logoutRequest } from '../utils/auth-api'
import { clearStoredSession, readStoredSession, writeStoredSession } from '../utils/session-storage'
import { AuthContext } from '../hooks/use-auth'
import type { LoginRequest, LoginResponse, MeResponse, MembershipSummary, PendingMfa, Session } from '../types/auth'

/** Empresa activa tras recibir membresías nuevas: se conserva si sigue entre ellas; con una sola no hay nada que elegir. */
const resolveActiveCompany = (current: string | null, memberships: MembershipSummary[]): string | null => {
  if (current && memberships.some((m) => m.companyPublicId === current)) return current
  return memberships.length === 1 ? memberships[0].companyPublicId : null
}

/** `/auth/me` puede responder algo que no es un usuario (p. ej. un proxy): entonces no se toma en cuenta. */
const isMe = (value: unknown): value is MeResponse =>
  typeof value === 'object' &&
  value !== null &&
  typeof (value as MeResponse).email === 'string' &&
  Array.isArray((value as MeResponse).memberships) &&
  typeof (value as MeResponse).expiresAt === 'string'

const sessionFromMe = (me: MeResponse, activeCompanyPublicId: string | null): Session => ({
  memberships: me.memberships,
  activeCompanyPublicId: resolveActiveCompany(activeCompanyPublicId, me.memberships),
  email: me.email,
  userId: String(me.userId),
  expiresAt: Date.parse(me.expiresAt),
})

export const AuthProvider = ({ children }: { children: ReactNode }) => {
  const [session, setSession] = useState<Session | null>(() => readStoredSession())
  // Sin nada guardado en esta pestaña puede haber igual una cookie de sesión válida (otra pestaña entró): se pregunta.
  const [checking, setChecking] = useState(() => session === null)
  const [sessionExpired, setSessionExpired] = useState(false)

  // Un 401 en una petición autenticada no desmonta la pantalla: se pide volver a entrar encima de ella, para no perder
  // lo capturado (SessionMonitor). Salir sí limpia la sesión y ProtectedRoute lleva a /login.
  useEffect(() => {
    setUnauthorizedHandler(() => setSessionExpired(true))
    return () => setUnauthorizedHandler(null)
  }, [])

  const updateSession = useCallback((next: Session) => {
    writeStoredSession(next)
    setSession(next)
  }, [])

  /** Trae del API quién es el usuario de la cookie; un fallo deja la sesión como estaba (el 401 ya avisa por su lado). */
  const refreshFromServer = useCallback(
    async (anonymous: boolean, companyPublicId?: string): Promise<boolean> => {
      try {
        const me = await fetchMe({ anonymous })
        if (!isMe(me)) return false
        updateSession(sessionFromMe(me, companyPublicId ?? readStoredSession()?.activeCompanyPublicId ?? null))
        return true
      } catch {
        return false
      }
    },
    [updateSession],
  )

  // Al montar: con algo guardado se pinta ya y se refresca por detrás (un 401 abre "Tu sesión venció"); sin nada, se
  // sondea en anónimo (un 401 solo significa "no hay sesión"). Después, login refresca por su cuenta.
  const [hadStoredSession] = useState(() => session !== null)
  useEffect(() => {
    let cancelled = false
    fetchMe({ anonymous: !hadStoredSession })
      .then((me) => {
        if (cancelled || !isMe(me)) return
        updateSession(sessionFromMe(me, readStoredSession()?.activeCompanyPublicId ?? null))
        if (!hadStoredSession) markAuthenticatedActivity()
      })
      .catch(() => undefined)
      .finally(() => {
        if (!cancelled) setChecking(false)
      })
    return () => {
      cancelled = true
    }
  }, [hadStoredSession, updateSession])

  const completeLogin = useCallback(
    (email: string, response: LoginResponse) => {
      markAuthenticatedActivity()
      // El correo identifica a la cuenta: si es otro usuario, empieza de cero (sin la empresa del anterior).
      const previous = session?.email?.toLowerCase() === email.toLowerCase() ? session : null
      updateSession({
        memberships: response.memberships,
        activeCompanyPublicId: resolveActiveCompany(previous?.activeCompanyPublicId ?? null, response.memberships),
        email,
        userId: previous?.userId ?? null,
        expiresAt: null,
      })
      setSessionExpired(false)
      void refreshFromServer(false)
    },
    [session, updateSession, refreshFromServer],
  )

  const login = useCallback(
    async (request: LoginRequest): Promise<PendingMfa | null> => {
      const response = await loginRequest(request)
      // Con reto pendiente el API no abrió sesión: entrar aquí mostraría "Tu sesión venció" en la primera petición.
      if (response.mfaChallenge)
        return { email: request.email, challenge: response.mfaChallenge, enrollmentRequired: response.mfaEnrollmentRequired === true }
      completeLogin(request.email, response)
      return null
    },
    [completeLogin],
  )

  // Tras registrarse el API ya puso la cookie: se entra con lo que diga /auth/me. En anónimo, porque un 401 aquí
  // solo significa "no quedó sesión" (la cuenta sí existe) y no debe abrir "Tu sesión venció".
  const enterWithServerSession = useCallback(async (): Promise<boolean> => {
    const entered = await refreshFromServer(true)
    if (entered) {
      markAuthenticatedActivity()
      setSessionExpired(false)
    }
    return entered
  }, [refreshFromServer])

  const openCompany = useCallback(
    async (companyPublicId: string): Promise<boolean> => {
      const refreshed = await refreshFromServer(false, companyPublicId)
      return refreshed && readStoredSession()?.activeCompanyPublicId === companyPublicId
    },
    [refreshFromServer],
  )

  const logout = useCallback(async () => {
    if (session && !sessionExpired) {
      try {
        await logoutRequest()
      } catch {
        // la sesión local se limpia de todas formas
      }
    }
    clearStoredSession()
    markAuthenticatedActivity(null)
    setSessionExpired(false)
    setSession(null)
  }, [session, sessionExpired])

  const selectCompany = useCallback(
    (companyPublicId: string) => {
      if (!session || !session.memberships.some((m) => m.companyPublicId === companyPublicId)) return
      updateSession({ ...session, activeCompanyPublicId: companyPublicId })
    },
    [session, updateSession],
  )

  const clearActiveCompany = useCallback(() => {
    if (session) updateSession({ ...session, activeCompanyPublicId: null })
  }, [session, updateSession])

  const expireSession = useCallback(() => setSessionExpired(true), [])

  const activeCompany = useMemo(
    () => session?.memberships.find((m) => m.companyPublicId === session.activeCompanyPublicId) ?? null,
    [session],
  )

  return (
    <AuthContext.Provider
      value={{
        isAuthenticated: session !== null,
        checking,
        userId: session?.userId ?? null,
        expiresAt: session?.expiresAt ?? null,
        memberships: session?.memberships ?? [],
        activeCompany,
        login,
        completeLogin,
        logout,
        selectCompany,
        clearActiveCompany,
        email: session?.email ?? null,
        sessionExpired,
        enterWithServerSession,
        openCompany,
        expireSession,
      }}
    >
      {children}
    </AuthContext.Provider>
  )
}
