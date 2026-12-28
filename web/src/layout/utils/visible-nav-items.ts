import type { MembershipSummary } from '../../auth/types/auth'
import type { Company } from '../../companies/types/company'
import { isAdmin } from '../../companies/utils/role-permissions'
import type { NavItem } from '../types/nav-item'

/** Entradas del menú que le sirven a este usuario en esta empresa. */
export const visibleNavItems = (items: NavItem[], membership: MembershipSummary | null, company: Company | null): NavItem[] =>
  items.filter(
    (item) => (!item.adminOnly || isAdmin(membership)) && (!item.countries || (company !== null && item.countries.includes(company.countryCode))),
  )
