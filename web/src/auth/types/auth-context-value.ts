import type { LoginRequest, LoginResponse, MembershipSummary, PendingMfa } from './auth'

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
  /**
   * Entra, o devuelve lo pendiente si la cuenta usa verificación en dos pasos. Con la sesión vencida no desmonta la
   * pantalla; si entra otro usuario, empieza una sesión nueva.
   */
  login: (request: LoginRequest) => Promise<PendingMfa | null>
  /** Abre la sesión con la respuesta que completó la verificación en dos pasos. */
  completeLogin: (email: string, response: LoginResponse) => void
  logout: () => Promise<void>
  selectCompany: (companyPublicId: string) => void
  clearActiveCompany: () => void
  /** Correo de la sesión, si se conoce. */
  email: string | null
  /** true cuando el API rechazó la sesión (o venció): la página sigue montada hasta volver a entrar o salir. */
  sessionExpired: boolean
  /** Entra con la sesión que el API ya abrió en la cookie (p. ej. al registrarse); false si no quedó sesión. */
  enterWithServerSession: () => Promise<boolean>
  /** Vuelve a leer las empresas del usuario y activa la indicada (p. ej. recién creada); false si no se pudo. */
  openCompany: (companyPublicId: string) => Promise<boolean>
  /** Marca la sesión como vencida (p. ej. el token pasó su hora de expiración). */
  expireSession: () => void
}
