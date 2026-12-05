import { useCallback, useEffect, useMemo, useState } from 'react'
import type { ReactNode } from 'react'
import { setUnauthorizedHandler } from '../../lib/http'
import { login as loginRequest, logout as logoutRequest } from '../utils/auth-api'
import { clearStoredSession, readStoredSession, writeStoredSession } from '../utils/session-storage'
import { AuthContext } from '../hooks/use-auth'
import type { LoginRequest, Session } from '../types/auth'

export const AuthProvider = ({ children }: { children: ReactNode }) => {
  const [session, setSession] = useState<Session | null>(() => readStoredSession())

  // Un 401 en cualquier petición autenticada cierra la sesión local; ProtectedRoute lleva a /login.
  useEffect(() => {
    setUnauthorizedHandler(() => {
      clearStoredSession()
      setSession(null)
    })
    return () => setUnauthorizedHandler(null)
  }, [])

  const updateSession = useCallback((next: Session) => {
    writeStoredSession(next)
    setSession(next)
  }, [])

  const login = useCallback(
    async (request: LoginRequest) => {
      const response = await loginRequest(request)
      updateSession({
        accessToken: response.accessToken,
        memberships: response.memberships,
        // Con una sola empresa no hay nada que elegir.
        activeCompanyPublicId: response.memberships.length === 1 ? response.memberships[0].companyPublicId : null,
      })
    },
    [updateSession],
  )

  const logout = useCallback(async () => {
    if (session) {
      try {
        await logoutRequest(session.accessToken)
      } catch {
        // la sesión local se limpia de todas formas
      }
    }
    clearStoredSession()
    setSession(null)
  }, [session])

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
      }}
    >
      {children}
    </AuthContext.Provider>
  )
}
