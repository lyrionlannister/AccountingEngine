export const CompanyMembershipRole = {
  Admin: 0,
  Accountant: 1,
  Viewer: 2,
} as const

export type MembershipSummary = {
  companyPublicId: string
  companyName: string
  role: (typeof CompanyMembershipRole)[keyof typeof CompanyMembershipRole]
}

export type LoginRequest = {
  email: string
  password: string
}

export type LoginResponse = {
  /** Reto de verificación en dos pasos: el API lo manda en vez de abrir la sesión. */
  mfaChallenge?: string | null
  /** La cuenta debe activar la verificación en dos pasos antes de poder entrar. */
  mfaEnrollmentRequired?: boolean
  /** Solo al activarla: se muestran una única vez. */
  recoveryCodes?: string[] | null
  memberships: MembershipSummary[]
}

/** Contraseña aceptada pero sin sesión: falta el código de la verificación en dos pasos (o activarla). */
export type PendingMfa = {
  email: string
  challenge: string
  enrollmentRequired: boolean
}

export type MfaEnrollmentData = {
  secret: string
  otpAuthUri: string
}

/** Respuesta de `GET /auth/me`: quién es el usuario de la cookie de sesión y cuándo vence su JWT. */
export type MeResponse = {
  userId: number
  email: string
  memberships: MembershipSummary[]
  /** Fecha ISO en que vence el JWT. */
  expiresAt: string
  mfaEnabled?: boolean
}

/**
 * Lo que la web recuerda de la sesión en `sessionStorage`. No contiene el token (vive en una cookie HttpOnly):
 * solo datos para pintar sin esperar, que `/auth/me` refresca al arrancar.
 */
export type Session = {
  memberships: MembershipSummary[]
  /** Empresa sobre la que opera la sesión; null hasta que el usuario elige (o no tiene empresas). */
  activeCompanyPublicId: string | null
  /** Correo con el que se entró, para proponerlo si hay que volver a entrar. */
  email?: string
  /** Id del usuario (como texto, igual que los actores de la auditoría); se conoce tras `/auth/me`. */
  userId?: string | null
  /** Vencimiento del JWT en milisegundos; se conoce tras `/auth/me`. */
  expiresAt?: number | null
}
