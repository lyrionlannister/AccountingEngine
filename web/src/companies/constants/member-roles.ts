import type { CompanyRoleName } from '../types/company-member'

export const MEMBER_ROLES: { value: CompanyRoleName; label: string; description: string }[] = [
  { value: 'Admin', label: 'Administrador', description: 'Todo, incluidos miembros, cierres y suscripción.' },
  { value: 'Accountant', label: 'Contador', description: 'Contabiliza y reversa; no administra la empresa.' },
  { value: 'Viewer', label: 'Consulta', description: 'Solo ve la información.' },
]
