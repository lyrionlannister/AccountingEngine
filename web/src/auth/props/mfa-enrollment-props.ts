import type { MfaEnrollmentData } from '../types/auth'

export type MfaEnrollmentProps = {
  onStart: () => Promise<MfaEnrollmentData>
  /** Confirma el primer código y devuelve los códigos de recuperación. */
  onConfirm: (code: string) => Promise<string[]>
  /** El usuario dijo que ya guardó sus códigos de recuperación. */
  onDone: () => void
}
