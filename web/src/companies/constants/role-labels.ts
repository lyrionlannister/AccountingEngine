import { CompanyMembershipRole } from '../../auth/types/auth'
import type { MembershipSummary } from '../../auth/types/auth'

export const ROLE_LABELS: Record<MembershipSummary['role'], string> = {
  [CompanyMembershipRole.Admin]: 'Administrador',
  [CompanyMembershipRole.Accountant]: 'Contador',
  [CompanyMembershipRole.Viewer]: 'Consulta',
}
