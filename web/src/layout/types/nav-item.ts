import type { LucideIcon } from 'lucide-react'

export type NavItem = {
  key: string
  label: string
  to: string
  icon: LucideIcon
  /** Grupo del sidebar; sin grupo (Inicio) no se pinta encabezado. */
  group?: string
  zone?: boolean
  /** Solo la ve un administrador de la empresa. El API lo vuelve a exigir. */
  adminOnly?: boolean
  /** Países de la empresa en los que existe; sin él, en todos. */
  countries?: string[]
  /** Si existe, la etiqueta sale de la terminología del país de la empresa. */
  term?: 'entries' | 'trialBalanceShort' | 'accountsNav' | 'opening'
}
