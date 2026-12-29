import { describe, expect, it } from 'vitest'
import { NAV_ITEMS } from '../../src/layout/constants/nav-items'

describe('Navegación propuesta Colombia', () => {
  it('agrupa Inicio, Libros, Operación, Cierre y control y Cuenta en orden', () => {
    expect(NAV_ITEMS.map((item) => `${item.group ?? 'Inicio'}:${item.label}`)).toEqual([
      'Inicio:Inicio',
      'Libros:Comprobantes',
      'Libros:Libro mayor',
      'Libros:Balance',
      'Libros:PUC',
      'Libros:Saldos iniciales',
      'Operación:Facturación',
      'Operación:Terceros y maestros',
      'Cierre y control:Periodos',
      'Cierre y control:Auditoría',
      'Cierre y control:Accesos',
      'Cuenta:Empresas y usuarios',
      'Cuenta:Suscripción',
      'Cuenta:Recordatorios',
      'Cuenta:Ajustes',
    ])
  })

  it('la zona verde es solo Libros y las rutas existentes no cambian', () => {
    expect(NAV_ITEMS.filter((item) => item.zone).map((item) => item.group)).toEqual(['Libros', 'Libros', 'Libros', 'Libros', 'Libros'])
    expect(NAV_ITEMS.map((item) => item.to)).toEqual([
      '/panel', '/polizas', '/libro-mayor', '/balanza', '/cuentas', '/apertura', '/facturacion', '/maestros',
      '/periodos', '/auditoria', '/accesos', '/miembros', '/suscripcion', '/recordatorios', '/cuenta',
    ])
  })
})
