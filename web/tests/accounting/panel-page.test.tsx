import { fireEvent, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { mockApi, paged, renderAppAt } from '../helpers/render-app'

const mx = { publicId: 'c-acme', name: 'Acme', countryCode: 'MX', isActive: true }
const marzo = { publicId: 'p-mar', name: 'Marzo 2027', startDate: '2027-03-01', endDate: '2027-03-31', status: 'Open', closedAt: null, closedBy: null }
const tbLine = (code: string, name: string, type: string, debitTotal: number, creditTotal: number) => ({
  accountPublicId: `a-${code}`, accountCode: code, accountName: name, nature: 'Debit', type,
  openingDebit: 0, openingCredit: 0, debitTotal, creditTotal, calculatedAt: '2027-03-31T00:00:00Z',
})
const entry = { publicId: 'je-1', voucherTypeCode: 'DIA', entryDate: '2027-03-15', sequenceNumber: 7, status: 'Posted', description: 'Venta de contado', sourceModule: null, sourceReference: null }

describe('Panel', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('calcula ingresos, gastos y utilidad del período desde la balanza y lista las pólizas recientes', async () => {
    mockApi([
      { match: (u) => u.endsWith('/api/companies/c-acme'), body: mx },
      { match: (u) => u.includes('/accounting-periods'), body: paged([marzo]) },
      {
        match: (u) => u.includes('/trial-balance'),
        body: {
          ...paged([tbLine('1105', 'Caja', 'Asset', 1000, 300), tbLine('4105', 'Ventas', 'Revenue', 0, 1000), tbLine('6105', 'Renta', 'Expense', 300, 0)], 3, 1, 100),
          totals: { openingDebit: 0, openingCredit: 0, debitTotal: 1300, creditTotal: 1300 },
        },
      },
      { match: (u) => u.includes('/journal-entries'), body: paged([entry], 1, 1, 5) },
    ])

    renderAppAt('/panel')

    await waitFor(() => expect(screen.getByTestId('kpi-revenue')).toHaveTextContent('1,000.00'))
    expect(screen.getByTestId('kpi-expense')).toHaveTextContent('300.00')
    expect(screen.getByTestId('kpi-profit')).toHaveTextContent('700.00')
    expect(screen.getByText('Venta de contado')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Panel financiero' })).toBeInTheDocument()
  })

  it('con más de 100 cuentas suma todas las páginas de la balanza para los indicadores', async () => {
    const fetchMock = mockApi([
      { match: (u) => u.endsWith('/api/companies/c-acme'), body: mx },
      { match: (u) => u.includes('/accounting-periods'), body: paged([marzo]) },
      {
        match: (u) => u.includes('/trial-balance') && u.includes('page=1&'),
        body: { ...paged([tbLine('4105', 'Ventas', 'Revenue', 0, 1000)], 101, 1, 100), totals: { openingDebit: 0, openingCredit: 0, debitTotal: 1250, creditTotal: 1250 } },
      },
      {
        match: (u) => u.includes('/trial-balance') && u.includes('page=2&'),
        body: { ...paged([tbLine('6105', 'Renta', 'Expense', 250, 0)], 101, 2, 100), totals: { openingDebit: 0, openingCredit: 0, debitTotal: 1250, creditTotal: 1250 } },
      },
      { match: (u) => u.includes('/journal-entries'), body: paged([]) },
    ])

    renderAppAt('/panel')

    await waitFor(() => expect(screen.getByTestId('kpi-profit')).toHaveTextContent('750.00'))
    expect(screen.getByTestId('kpi-revenue')).toHaveTextContent('1,000.00')
    expect(screen.getByTestId('kpi-expense')).toHaveTextContent('250.00')
    expect(fetchMock.mock.calls.filter((c) => String(c[0]).includes('/trial-balance'))).toHaveLength(2)
  })

  it('al volver a la pestaña con datos de hace más de 15 s, vuelve a pedirlos; el botón Actualizar también', async () => {
    const fetchMock = mockApi([
      { match: (u) => u.endsWith('/api/companies/c-acme'), body: mx },
      { match: (u) => u.includes('/accounting-periods'), body: paged([marzo]) },
      { match: (u) => u.includes('/trial-balance'), body: { ...paged([tbLine('4105', 'Ventas', 'Revenue', 0, 10)], 1, 1, 100), totals: { openingDebit: 0, openingCredit: 0, debitTotal: 10, creditTotal: 10 } } },
      { match: (u) => u.includes('/journal-entries'), body: paged([]) },
    ])
    const balanceCalls = () => fetchMock.mock.calls.filter((c) => String(c[0]).includes('/trial-balance')).length
    renderAppAt('/panel')
    await screen.findByText(/Datos descargados a las|Saldos calculados el/)
    expect(balanceCalls()).toBe(1)

    window.dispatchEvent(new Event('focus'))
    expect(balanceCalls()).toBe(1)

    const now = Date.now()
    vi.spyOn(Date, 'now').mockReturnValue(now + 16_000)
    window.dispatchEvent(new Event('focus'))
    await waitFor(() => expect(balanceCalls()).toBe(2))
    vi.restoreAllMocks()

    fireEvent.click(screen.getByRole('button', { name: 'Actualizar panel' }))
    await waitFor(() => expect(balanceCalls()).toBe(3))
  })
})
