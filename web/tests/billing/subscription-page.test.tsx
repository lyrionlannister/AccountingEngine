import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { ThreeDsFrame } from '../../src/billing/components/three-ds-frame'
import { mockApi, renderAppAt } from '../helpers/render-app'

const plan = { key: 'basico', name: 'Básico', countryCode: 'CO', currencyCode: 'COP', price: 49900, periodMonths: 1, trialDays: 14, maxCompanies: 1, maxUsers: 3 }
const overview = (chargeDue: boolean, status = 'Active') => ({
  countryCode: 'CO', gatewayAvailable: true, providerKey: 'wompi', providerEnvironment: 'sandbox', plans: [plan],
  subscription: { publicId: 's', planKey: 'basico', planName: 'Básico', price: 49900, currencyCode: 'COP', periodMonths: 1, status, cardLastFour: '4242', cancelAtPeriodEnd: false, chargeDue },
})
const routes = (chargeDue: boolean, status?: string) => [
  { match: (u: string) => u.endsWith('/billing/overview'), body: overview(chargeDue, status) },
  { match: (u: string) => u.endsWith('/billing/charge-now'), body: {} },
]

describe('Cobrar ahora', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it.each([
    [false, 'Active'],
    [true, 'Cancelled'],
  ])('no se ofrece si no hay nada por pagar o está cancelada (%s, %s)', async (chargeDue, status) => {
    mockApi(routes(chargeDue, status))
    renderAppAt('/suscripcion')
    expect(await screen.findByText(/Plan Básico/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Cobrar ahora' })).not.toBeInTheDocument()
  })

  it('con un período por pagar pide confirmar el importe antes de cobrar', async () => {
    const fetchMock = mockApi(routes(true))
    renderAppAt('/suscripcion')
    fireEvent.click(await screen.findByRole('button', { name: 'Cobrar ahora' }))
    const charged = () => fetchMock.mock.calls.filter((c) => String(c[0]).endsWith('/charge-now')).length
    expect(charged()).toBe(0)
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: /Cobrar \$\s?49\.900/ }))
    await waitFor(() => expect(charged()).toBe(1))
  })
})

describe('Autenticación 3D Secure', () => {
  it('se carga aislada y solo recibe el contenido si su propio marco lo pide', () => {
    render(<ThreeDsFrame html="<form></form>" />)
    const frame = screen.getByTitle('Autenticación 3D Secure del banco') as HTMLIFrameElement
    expect(frame.getAttribute('sandbox')).not.toContain('allow-same-origin')
    const post = vi.spyOn(frame.contentWindow!, 'postMessage').mockImplementation(() => {})
    window.dispatchEvent(new MessageEvent('message', { data: '3ds-ready', source: window }))
    expect(post).not.toHaveBeenCalled()
    window.dispatchEvent(new MessageEvent('message', { data: '3ds-ready', source: frame.contentWindow }))
    expect(post).toHaveBeenCalledWith('<form></form>', '*')
  })
})
