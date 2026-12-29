import { screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { mockApi, renderAppAt } from '../helpers/render-app'

const plan = { key: 'basico', name: 'Básico', countryCode: 'CO', currencyCode: 'COP', price: 49900, periodMonths: 1, trialDays: 14, maxCompanies: 1, maxUsers: 3 }
const overview = {
  countryCode: 'CO', gatewayAvailable: true, providerKey: 'wompi', providerEnvironment: 'sandbox', plans: [plan],
  subscription: {
    publicId: 's', planKey: 'basico', planName: 'Básico', price: 49900, currencyCode: 'COP', periodMonths: 1,
    status: 'Active', cardBrand: 'Visa', cardLastFour: '4242', cardExpMonth: '12', cardExpYear: '30',
    nextChargeAt: '2027-01-15T12:00:00Z', cancelAtPeriodEnd: false, chargeDue: true,
  },
}

describe('Suscripción informativa', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('muestra plan, estado, próximo cobro y método sin cobrar aquí', async () => {
    const fetchMock = mockApi([{ match: (u: string) => u.endsWith('/billing/overview'), body: overview }])
    renderAppAt('/suscripcion')

    expect(await screen.findByText('Plan Básico')).toBeInTheDocument()
    expect(screen.getByText('Activa')).toBeInTheDocument()
    expect(screen.getByText(/15 de ene de 2027/)).toBeInTheDocument()
    expect(screen.getByText(/Visa terminada en 4242/)).toBeInTheDocument()
    expect(screen.getAllByText(/servicio de pagos de Innoval/).length).toBeGreaterThan(0)
    // Sin checkout ni pasarela en la UI: nada que capturar ni cobrar.
    expect(screen.queryByRole('button', { name: /Cobrar|pagar|prueba gratuita/i })).not.toBeInTheDocument()
    expect(screen.queryByLabelText(/tarjeta|CVC/i)).not.toBeInTheDocument()
    expect(fetchMock.mock.calls.some((c) => /checkout|charge-now|payment-method/.test(String(c[0])))).toBe(false)
  })
})
