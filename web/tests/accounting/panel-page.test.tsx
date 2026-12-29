import { fireEvent, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { mockApi, paged, renderAppAt } from '../helpers/render-app'

const co = { publicId: 'c-acme', name: 'Acme SAS', countryCode: 'CO', isActive: true }
const febrero = { publicId: 'p-feb', name: 'Febrero 2027', startDate: '2027-02-01', endDate: '2027-02-28', status: 'Open', closedAt: null, closedBy: null }

const dashboard = {
  date: '2027-02-15',
  currencyCode: 'COP',
  currentPeriod: { publicId: 'p-feb', name: 'Febrero 2027', startDate: '2027-02-01', endDate: '2027-02-28', daysToClose: 13 },
  balances: {
    cashAndBanks: 1500000,
    accountsReceivable: 900000,
    accountsPayable: 700000,
    revenueThisMonth: 1900000,
    expensesThisMonth: 1150000,
    resultThisMonth: 750000,
  },
  tasks: [
    { kind: 'rejected-invoices', title: 'Facturas rechazadas', detail: 'El proveedor las rechazó.', count: 2, severity: 'high', link: '/facturacion' },
    { kind: 'draft-entries', title: 'Comprobantes en borrador', detail: 'Sin contabilizar.', count: 3, severity: 'medium', link: '/polizas' },
  ],
  upcomingReminders: [
    { publicId: 'r-1', title: 'Pagar nómina', dueAtUtc: '2027-02-16T14:00:00Z', urgent: true },
  ],
  notices: [
    { publicId: 'n-1', kind: 'InvoiceRejected', title: 'Factura rechazada', body: 'FAJ44a', link: '/facturacion', isRead: false, createdAt: '2027-02-15T13:00:00Z' },
  ],
  unreadNotifications: 1,
  monthlyFlow: [
    { year: 2026, month: 9, revenue: 500000, expenses: 200000 },
    { year: 2026, month: 10, revenue: 0, expenses: 0 },
    { year: 2026, month: 11, revenue: 600000, expenses: 300000 },
    { year: 2026, month: 12, revenue: 700000, expenses: 350000 },
    { year: 2027, month: 1, revenue: 800000, expenses: 400000 },
    { year: 2027, month: 2, revenue: 1900000, expenses: 1150000 },
  ],
}

const routes = (body: unknown = dashboard) => [
  { match: (u: string) => u.endsWith('/api/companies/c-acme'), body: co },
  { match: (u: string) => u.includes('/accounting-periods'), body: paged([febrero]) },
  { match: (u: string) => u.includes('/dashboard/today'), body },
]

describe('Panel del día', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('muestra saldos héroe en COP, tareas, recordatorios, avisos y gráfica desde una sola llamada', async () => {
    const fetchMock = mockApi(routes())

    renderAppAt('/panel')

    await waitFor(() => expect(screen.getByTestId('hero-cash-and-banks')).toHaveTextContent('1.500.000,00'))
    expect(screen.getByTestId('hero-receivable')).toHaveTextContent('900.000,00')
    expect(screen.getByTestId('hero-payable')).toHaveTextContent('700.000,00')
    expect(screen.getByTestId('kpi-revenue')).toHaveTextContent('1.900.000,00')
    expect(screen.getByTestId('kpi-expense')).toHaveTextContent('1.150.000,00')
    expect(screen.getByTestId('kpi-profit')).toHaveTextContent('750.000,00')
    expect(screen.getByRole('heading', { name: 'Panel del día' })).toBeInTheDocument()
    expect(screen.getByText(/Febrero 2027 · cierra en 13 días/)).toBeInTheDocument()

    const rejected = screen.getByRole('link', { name: /Facturas rechazadas/ })
    expect(rejected).toHaveAttribute('href', '/facturacion')
    expect(screen.getByRole('link', { name: /Comprobantes en borrador/ })).toHaveAttribute('href', '/polizas')
    expect(screen.getByText('Pagar nómina')).toBeInTheDocument()
    expect(screen.getByText('Factura rechazada')).toBeInTheDocument()
    expect(screen.getByText('1 sin leer')).toBeInTheDocument()
    expect(screen.getByTestId('monthly-flow-chart')).toBeInTheDocument()

    const urls = fetchMock.mock.calls.map((c) => String(c[0]))
    expect(urls.filter((u) => u.includes('/dashboard/today'))).toHaveLength(1)
    expect(urls.some((u) => u.includes('/trial-balance'))).toBe(false)
    expect(urls.some((u) => u.includes('/journal-entries'))).toBe(false)
  })

  it('sin pendientes dice que nada está pendiente y sin período abierto lo anuncia', async () => {
    mockApi(routes({
      ...dashboard,
      currentPeriod: null,
      tasks: [],
      upcomingReminders: [],
      notices: [],
      unreadNotifications: 0,
    }))

    renderAppAt('/panel')

    await waitFor(() => expect(screen.getByText(/Nada pendiente/)).toBeInTheDocument())
    expect(screen.getByText(/Sin período abierto/)).toBeInTheDocument()
    expect(screen.getByText(/No tienes recordatorios próximos/)).toBeInTheDocument()
  })

  it('al volver a la pestaña con datos de hace más de 15 s, vuelve a pedirlos; el botón Actualizar también', async () => {
    const fetchMock = mockApi(routes())
    const dashboardCalls = () => fetchMock.mock.calls.filter((c) => String(c[0]).includes('/dashboard/today')).length

    renderAppAt('/panel')

    await screen.findByText(/Datos descargados a las/)
    expect(dashboardCalls()).toBe(1)

    window.dispatchEvent(new Event('focus'))
    expect(dashboardCalls()).toBe(1)

    const now = Date.now()
    vi.spyOn(Date, 'now').mockReturnValue(now + 16_000)
    window.dispatchEvent(new Event('focus'))
    await waitFor(() => expect(dashboardCalls()).toBe(2))
    vi.restoreAllMocks()

    fireEvent.click(screen.getByRole('button', { name: 'Actualizar panel' }))
    await waitFor(() => expect(dashboardCalls()).toBe(3))
  })
})
