import type { CompanyRoleName } from '../types/company-member'

export type RoleFieldProps = {
  id: string
  value: CompanyRoleName
  onChange: (role: CompanyRoleName) => void
}
