import type { LoginResponse, PendingMfa } from '../types/auth'

export type MfaStepProps = {
  pending: PendingMfa
  onVerified: (response: LoginResponse) => void
  /** Vuelve a la contraseña (p. ej. si el reto venció). */
  onBack: () => void
}
