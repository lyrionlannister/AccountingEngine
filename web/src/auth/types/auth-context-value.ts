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
}
