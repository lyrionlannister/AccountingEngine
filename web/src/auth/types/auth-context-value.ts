import type { LoginRequest, MembershipSummary } from './auth'

export type AuthContextValue = {
  isAuthenticated: boolean
  /** true mientras se pregunta al API si la cookie de esta pestaña ya trae una sesión (no hay nada guardado). */
  checking: boolean
  /** Id del usuario de la sesión, como texto (así vienen los actores de la auditoría); null hasta conocerlo. */
  userId: string | null
  /** Vencimiento del JWT de la cookie, en milisegundos; null hasta conocerlo. */
  expiresAt: number | null
  memberships: MembershipSummary[]
  activeCompany: MembershipSummary | null
  login: (request: LoginRequest) => Promise<void>
  logout: () => Promise<void>
  selectCompany: (companyPublicId: string) => void
  clearActiveCompany: () => void
  /** Correo de la sesión, si se conoce. */
  email: string | null
  /** true cuando el API rechazó la sesión (o venció): la página sigue montada hasta volver a entrar o salir. */
  sessionExpired: boolean
  /** Vuelve a entrar sin desmontar la pantalla; si es otro usuario, empieza una sesión nueva. */
  reauthenticate: (request: LoginRequest) => Promise<void>
  /** Entra con la sesión que el API ya abrió en la cookie (p. ej. al registrarse); false si no quedó sesión. */
  enterWithServerSession: () => Promise<boolean>
  /** Marca la sesión como vencida (p. ej. el token pasó su hora de expiración). */
  expireSession: () => void
}
