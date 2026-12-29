import { Bell, BookOpen, BookText, CalendarRange, CreditCard, Database, History, Home, ListTree, ReceiptText, Scale, Settings, ShieldCheck, Sunrise, Users } from 'lucide-react'
import type { NavItem } from '../types/nav-item'

/**
 * Navegación de la propuesta Colombia: Inicio, Libros (zona verde #0E6B53),
 * Operación, Cierre y control y Cuenta. Las rutas existentes no cambian.
 */
export const NAV_ITEMS: NavItem[] = [
  { key: 'inicio', label: 'Inicio', to: '/panel', icon: Home },
  { key: 'comprobantes', label: 'Comprobantes', term: 'entries', to: '/polizas', icon: BookText, group: 'Libros', zone: true },
  { key: 'libro-mayor', label: 'Libro mayor', to: '/libro-mayor', icon: BookOpen, group: 'Libros', zone: true },
  { key: 'balance', label: 'Balance', term: 'trialBalanceShort', to: '/balanza', icon: Scale, group: 'Libros', zone: true },
  { key: 'puc', label: 'PUC', term: 'accountsNav', to: '/cuentas', icon: ListTree, group: 'Libros', zone: true },
  { key: 'saldos-iniciales', label: 'Saldos iniciales', term: 'opening', to: '/apertura', icon: Sunrise, group: 'Libros', zone: true },
  { key: 'facturacion', label: 'Facturación', to: '/facturacion', icon: ReceiptText, group: 'Operación', countries: ['CO'] },
  { key: 'terceros-y-maestros', label: 'Terceros y maestros', to: '/maestros', icon: Database, group: 'Operación' },
  { key: 'periodos', label: 'Periodos', to: '/periodos', icon: CalendarRange, group: 'Cierre y control' },
  { key: 'auditoria', label: 'Auditoría', to: '/auditoria', icon: History, group: 'Cierre y control' },
  { key: 'accesos', label: 'Accesos', to: '/accesos', icon: ShieldCheck, group: 'Cierre y control' },
  { key: 'empresas-y-usuarios', label: 'Empresas y usuarios', to: '/miembros', icon: Users, group: 'Cuenta', adminOnly: true },
  { key: 'suscripcion', label: 'Suscripción', to: '/suscripcion', icon: CreditCard, group: 'Cuenta' },
  { key: 'recordatorios', label: 'Recordatorios', to: '/recordatorios', icon: Bell, group: 'Cuenta' },
  { key: 'ajustes', label: 'Ajustes', to: '/cuenta', icon: Settings, group: 'Cuenta' },
]
