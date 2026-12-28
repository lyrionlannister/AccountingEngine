import type { LucideIcon } from 'lucide-react'

export type NavItem = {
  key: string
  label: string
  to: string
  icon: LucideIcon
  group: string
  zone?: boolean
  /** Solo la ve un administrador de la empresa. El API lo vuelve a exigir. */
  adminOnly?: boolean
  /** Países de la empresa en los que existe; sin él, en todos. */
  countries?: string[]
  /** Si existe, la etiqueta sale de la terminología del país de la empresa (P-W4). */
  term?: 'entries' | 'trialBalanceShort' | 'accountsNav' | 'opening'
}
