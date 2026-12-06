import { screen, waitFor, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { calledUrls, mockApi, paged, renderAppAt } from '../helpers/render-app'

const mx = { publicId: 'c-acme', name: 'Acme', countryCode: 'MX', isActive: true }
const enero = { publicId: 'p-ene', name: 'Enero 2027', startDate: '2027-01-01', endDate: '2027-01-31', status: 'Open', closedAt: null, closedBy: null }
const line = (accountCode: string, accountName: string, nature: string, openingDebit: number, debitTotal: number, creditTotal: number) => ({
  accountPublicId: `a-${accountCode}`, accountCode, accountName, nature, type: 'Asset',
  openingDebit, openingCredit: 0, debitTotal, creditTotal, calculatedAt: debitTotal || creditTotal ? '2027-01-31T00:00:00Z' : null,
})

describe('Balanza de comprobación', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('muestra la balanza del período en curso con los totales del período completo', async () => {
    const fetchMock = mockApi([
      { match: (u) => u.endsWith('/api/companies/c-acme'), body: mx },
      { match: (u) => u.includes('/accounting-periods'), body: paged([enero]) },
      {
        match: (u) => u.includes('/trial-balance'),
        // Página con una sola cuenta, pero los totales del API cubren todo el período.
        body: {
          ...paged([line('1105', 'Caja', 'Debit', 1000, 250, 0), line('1110', 'Bancos', 'Debit', 0, 0, 0)], 3),
          totals: { openingDebit: 1000, openingCredit: 0, debitTotal: 250, creditTotal: 250 },
        },
      },
    ])

    renderAppAt('/balanza')

    await waitFor(() => expect(screen.getByText('Caja')).toBeInTheDocument())
    expect(calledUrls(fetchMock)).toContain('/api/companies/c-acme/trial-balance?period=p-ene&page=1&pageSize=100')

    const caja = screen.getByText('Caja').closest('tr')!
    expect(within(caja).getByText('1,000.00 D')).toBeInTheDocument()
    expect(within(caja).getByText('1,250.00 D')).toBeInTheDocument()

    // Una cuenta sin movimiento aparece en cero, no se omite.
    const bancos = screen.getByText('Bancos').closest('tr')!
    expect(within(bancos).getAllByText('0.00').length).toBeGreaterThan(0)

    expect(screen.getByTestId('trial-total-debit')).toHaveTextContent('250.00')
    expect(screen.getByTestId('trial-total-credit')).toHaveTextContent('250.00')
    expect(screen.getByTestId('trial-total-opening')).toHaveTextContent('1,000.00 D')
    expect(screen.getByText('Cuadrada')).toBeInTheDocument()
    expect(screen.getByText(/El saldo inicial incluye la apertura y lo que arrastran los períodos anteriores/)).toBeInTheDocument()
  })

  it('sin períodos explica que no hay balanza', async () => {
    mockApi([
      { match: (u) => u.endsWith('/api/companies/c-acme'), body: mx },
      { match: (u) => u.includes('/accounting-periods'), body: paged([]) },
    ])

    renderAppAt('/balanza')

    await waitFor(() => expect(screen.getByText('Crea un período contable para ver su balanza.')).toBeInTheDocument())
  })
})
