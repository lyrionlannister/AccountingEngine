import { deleteJson, patchJson, postJson } from '../../lib/http'
import type { Company } from '../types/company'
import type { CompanyMember, CompanyRoleName } from '../types/company-member'

export const createCompany = (body: { name: string; countryCode: string; basedOnCompanyPublicId: string }): Promise<Company> =>
  postJson<Company>('/companies', body)

export const addMember = (companyPublicId: string, body: { email: string; role: CompanyRoleName }): Promise<CompanyMember> =>
  postJson<CompanyMember>(`/companies/${companyPublicId}/memberships`, body)

export const changeMemberRole = (companyPublicId: string, membershipPublicId: string, role: CompanyRoleName): Promise<void> =>
  patchJson<void>(`/companies/${companyPublicId}/memberships/${membershipPublicId}/role`, { role })

export const revokeMember = (companyPublicId: string, membershipPublicId: string): Promise<void> =>
  deleteJson<void>(`/companies/${companyPublicId}/memberships/${membershipPublicId}`)
