export type CompanyRoleName = 'Admin' | 'Accountant' | 'Viewer'

export type CompanyMember = {
  membershipPublicId: string
  userPublicId: string
  email: string
  role: CompanyRoleName
  grantedAt: string
}
