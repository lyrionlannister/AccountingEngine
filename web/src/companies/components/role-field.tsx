import { Field } from '../../ui/components/field'
import { Select } from '../../ui/components/select'
import { MEMBER_ROLES } from '../constants/member-roles'
import type { RoleFieldProps } from '../props/role-field-props'
import type { CompanyRoleName } from '../types/company-member'

export const RoleField = ({ id, value, onChange }: RoleFieldProps) => (
  <Field id={id} label="Rol" help={MEMBER_ROLES.find((r) => r.value === value)?.description}>
    <Select id={id} value={value} onChange={(e) => onChange(e.target.value as CompanyRoleName)}>
      {MEMBER_ROLES.map((role) => (
        <option key={role.value} value={role.value}>
          {role.label}
        </option>
      ))}
    </Select>
  </Field>
)
