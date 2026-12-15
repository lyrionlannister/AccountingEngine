import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ReactNode } from 'react'
import { markAuthenticatedActivity, setUnauthorizedHandler } from '../../lib/http'
import { login as loginRequest, logout as logoutRequest } from '../utils/auth-api'
import { clearStoredSession, readStoredSession, writeStoredSession } from '../utils/session-storage'
import { readTokenClaims } from '../utils/token-claims'
import { AuthContext } from '../hooks/use-auth'
import type { LoginRequest, Session } from '../types/auth'

export const AuthProvider = ({ children }: { children: ReactNode }) => {
  const [session, setSession] = useState<Session | null>(() => readStoredSession())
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

  const login = useCallback(
    async (request: LoginRequest) => {
      const response = await loginRequest(request)
      markAuthenticatedActivity()
      setSessionExpired(false)
      updateSession({
        accessToken: response.accessToken,
        memberships: response.memberships,
        // Con una sola empresa no hay nada que elegir.
        activeCompanyPublicId: response.memberships.length === 1 ? response.memberships[0].companyPublicId : null,
        email: request.email,
      })
    },
    [updateSession],
  )

  const reauthenticate = useCallback(
    async (request: LoginRequest) => {
      const response = await loginRequest(request)
      markAuthenticatedActivity()
      const sameUser = session !== null && readTokenClaims(session.accessToken).sub === readTokenClaims(response.accessToken).sub
      const keepCompany =
        sameUser && session?.activeCompanyPublicId && response.memberships.some((m) => m.companyPublicId === session.activeCompanyPublicId)
      updateSession({
        accessToken: response.accessToken,
        memberships: response.memberships,
        activeCompanyPublicId: keepCompany
          ? session!.activeCompanyPublicId
          : response.memberships.length === 1
            ? response.memberships[0].companyPublicId
            : null,
        email: request.email,
      })
      setSessionExpired(false)
    },
    [session, updateSession],
  )

  const logout = useCallback(async () => {
    if (session && !sessionExpired) {
      try {
        await logoutRequest(session.accessToken)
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
        accessToken: session?.accessToken ?? null,
        memberships: session?.memberships ?? [],
        activeCompany,
        login,
        logout,
        selectCompany,
        clearActiveCompany,
        email: session?.email ?? null,
        sessionExpired,
        reauthenticate,
        expireSession,
      }}
    >
      {children}
    </AuthContext.Provider>
  )
}
