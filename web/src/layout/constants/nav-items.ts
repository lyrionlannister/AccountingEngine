import { Bell, BookText, CalendarRange, CreditCard, Database, History, LayoutGrid, ListTree, Scale, Sunrise } from 'lucide-react'
import type { NavItem } from '../types/nav-item'

export const NAV_ITEMS: NavItem[] = [
  { key: 'panel', label: 'Panel', to: '/panel', icon: LayoutGrid, group: 'General' },
  { key: 'polizas', label: 'Pólizas', term: 'entries', to: '/polizas', icon: BookText, group: 'Contabilidad', zone: true },
  { key: 'balanza', label: 'Balanza', term: 'trialBalanceShort', to: '/balanza', icon: Scale, group: 'Contabilidad', zone: true },
  { key: 'cuentas', label: 'Cuentas', term: 'accountsNav', to: '/cuentas', icon: ListTree, group: 'Contabilidad', zone: true },
  { key: 'maestros', label: 'Maestros', to: '/maestros', icon: Database, group: 'Contabilidad', zone: true },
  { key: 'apertura', label: 'Apertura', term: 'opening', to: '/apertura', icon: Sunrise, group: 'Contabilidad', zone: true },
  { key: 'periodos', label: 'Períodos', to: '/periodos', icon: CalendarRange, group: 'Contabilidad', zone: true },
  { key: 'auditoria', label: 'Auditoría', to: '/auditoria', icon: History, group: 'Contabilidad', zone: true },
  { key: 'suscripcion', label: 'Suscripción', to: '/suscripcion', icon: CreditCard, group: 'Cuenta' },
  { key: 'recordatorios', label: 'Recordatorios', to: '/recordatorios', icon: Bell, group: 'Cuenta' },
]

export const NAV_GROUP_START_KEYS = new Set(
  NAV_ITEMS.filter((item, i, all) => i === 0 || all[i - 1].group !== item.group).map((item) => item.key),
)
