import type { LucideIcon } from 'lucide-react'

export type NavItem = {
  key: string
  label: string
  to: string
  icon: LucideIcon
  group: string
  zone?: boolean
  /** Si existe, la etiqueta sale de la terminología del país de la empresa (P-W4). */
  term?: 'entries' | 'trialBalanceShort' | 'accountsNav' | 'opening'
}
