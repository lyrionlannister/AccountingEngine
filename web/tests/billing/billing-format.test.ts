import { describe, expect, it } from 'vitest'
import {
  decodeThreeDsHtml,
  formatCop,
  subscriptionStatusLabel,
  wompiBaseUrl,
} from '../../src/billing/utils/billing-format'

describe('formatCop', () => {
  it('formatea pesos colombianos con separador de miles es-CO', () => {
    expect(formatCop(49900)).toContain('49.900')
    expect(formatCop(49900)).toContain('COP')
    expect(formatCop(199900)).toContain('199.900')
  })
})

describe('subscriptionStatusLabel', () => {
  it('traduce los estados de la suscripción', () => {
    expect(subscriptionStatusLabel('Trial')).toBe('En prueba gratuita')
    expect(subscriptionStatusLabel('Grace')).toBe('En gracia por pago rechazado')
    expect(subscriptionStatusLabel('Cancelled')).toBe('Cancelada')
  })
})

describe('wompiBaseUrl', () => {
  it('separa sandbox de producción', () => {
    expect(wompiBaseUrl('sandbox')).toBe('https://sandbox.wompi.co/v1')
    expect(wompiBaseUrl('production')).toBe('https://production.wompi.co/v1')
  })
})

describe('decodeThreeDsHtml', () => {
  it('decodifica entidades del challenge 3DS', () => {
    expect(decodeThreeDsHtml('&lt;form&gt;&lt;/form&gt;')).toBe('<form></form>')
  })
})
