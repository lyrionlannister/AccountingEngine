import { screen, waitFor } from '@testing-library/react'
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

  it('con más de una página de balanza no muestra cifras parciales', async () => {
    mockApi([
      { match: (u) => u.endsWith('/api/companies/c-acme'), body: mx },
      { match: (u) => u.includes('/accounting-periods'), body: paged([marzo]) },
      {
        match: (u) => u.includes('/trial-balance'),
        body: { ...paged([tbLine('4105', 'Ventas', 'Revenue', 0, 10)], 150, 1, 100), totals: { openingDebit: 0, openingCredit: 0, debitTotal: 10, creditTotal: 10 } },
      },
      { match: (u) => u.includes('/journal-entries'), body: paged([]) },
    ])

    renderAppAt('/panel')

    await waitFor(() => expect(screen.getByText(/más de 100 cuentas/i)).toBeInTheDocument())
    expect(screen.queryByTestId('kpi-revenue')).not.toBeInTheDocument()
  })
})
