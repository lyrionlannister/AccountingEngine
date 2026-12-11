import type { LoginRequest, MembershipSummary } from './auth'

export type AuthContextValue = {
  isAuthenticated: boolean
  accessToken: string | null
  memberships: MembershipSummary[]
  activeCompany: MembershipSummary | null
  login: (request: LoginRequest) => Promise<void>
  logout: () => Promise<void>
  selectCompany: (companyPublicId: string) => void
  clearActiveCompany: () => void
  /** Correo de la sesión, si se conoce. */
  email: string | null
  /** true cuando el API rechazó el token (o venció): la página sigue montada hasta volver a entrar o salir. */
  sessionExpired: boolean
  /** Vuelve a entrar sin desmontar la pantalla; si es otro usuario, empieza una sesión nueva. */
  reauthenticate: (request: LoginRequest) => Promise<void>
  /** Marca la sesión como vencida (p. ej. el token pasó su hora de expiración). */
  expireSession: () => void
}
