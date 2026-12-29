import { describe, expect, it } from 'vitest'
import { formatCop, subscriptionStatusLabel } from '../../src/billing/utils/billing-format'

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
