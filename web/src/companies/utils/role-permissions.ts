import { CompanyMembershipRole } from '../../auth/types/auth'
import type { MembershipSummary } from '../../auth/types/auth'

/** Contabilizar y revertir: Admin y Accountant (D-04). El API lo vuelve a exigir; aquí solo se evita ofrecerlo. */
export const canPostEntries = (membership: MembershipSummary | null): boolean =>
  membership?.role === CompanyMembershipRole.Admin || membership?.role === CompanyMembershipRole.Accountant

/** Cerrar períodos y dar de alta maestros: solo Admin (D-04). */
export const isAdmin = (membership: MembershipSummary | null): boolean => membership?.role === CompanyMembershipRole.Admin

/** Solicitar la reapertura de un período cerrado: Admin y Accountant. Resolverla: solo Admin, y no la propia. */
export const canRequestReopen = canPostEntries
