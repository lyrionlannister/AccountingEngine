import { screen, waitFor, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { calledUrls, mockApi, paged, renderAppAt } from '../helpers/render-app'

const co = { publicId: 'c-acme', name: 'Acme SAS', countryCode: 'CO', isActive: true }
const febrero = {
  publicId: 'p-feb', name: 'Febrero 2027', startDate: '2027-02-01', endDate: '2027-02-28',
  status: 'Open', closedAt: null, closedBy: null,
}
const caja = {
  publicId: 'a-caja', code: '110505', name: 'Caja general', nature: 'Debit', type: 'Asset',
  parentPublicId: null, allowsPosting: true, requiresCostCenter: false, requiresParty: false, isActive: true,
}
const agrupacion = { ...caja, publicId: 'a-11', code: '11', name: 'Disponible', allowsPosting: false }

const ledgerBody = {
  accountPublicId: 'a-caja', accountCode: '110505', accountName: 'Caja general', nature: 'Debit',
  from: '2027-02-01', to: '2027-02-28',
  items: [
    {
      journalEntryPublicId: 'e-3', lineNumber: 1, entryDate: '2027-02-05', sequenceNumber: 3,
      voucherTypeCode: 'CC', partyPublicId: 't-1', partyCode: '900123', partyName: 'Cliente Mostrador',
      description: 'Venta mostrador', debit: 100000, credit: 0, runningBalance: 1400000,
    },
    {
      journalEntryPublicId: 'e-4', lineNumber: 2, entryDate: '2027-02-20', sequenceNumber: 4,
      voucherTypeCode: 'CE', partyPublicId: null, partyCode: null, partyName: null,
      description: 'Pago de arriendo', debit: 0, credit: 50000, runningBalance: 1350000,
    },
  ],
  page: 1, pageSize: 50, totalItems: 2, totalPages: 1,
  totals: { openingBalance: 1300000, debitTotal: 100000, creditTotal: 50000, closingBalance: 1350000, currencyCode: 'COP' },
}

describe('Libro mayor', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('muestra movimientos con saldo acumulado en COP y enlace al comprobante', async () => {
    const fetchMock = mockApi([
      { match: (u) => u.endsWith('/api/companies/c-acme'), body: co },
      { match: (u) => u.includes('/accounting-periods'), body: paged([febrero]) },
      { match: (u) => u.includes('/accounts/a-caja/ledger'), body: ledgerBody },
      { match: (u) => u.includes('/accounts'), body: paged([agrupacion, caja]) },
    ])

    renderAppAt('/libro-mayor?account=a-caja&from=2027-02-01&to=2027-02-28')

    await waitFor(() => expect(screen.getByText('Venta mostrador')).toBeInTheDocument())
    expect(calledUrls(fetchMock)).toContain(
      '/api/companies/c-acme/accounts/a-caja/ledger?from=2027-02-01&to=2027-02-28&page=1&pageSize=50',
    )
    expect(screen.getAllByRole('link', { name: /Libro mayor/ }).some((l) => l.getAttribute('href') === '/libro-mayor')).toBe(true)
    expect(screen.getByText(/en COP/)).toBeInTheDocument()

    expect(screen.getByTestId('ledger-opening')).toHaveTextContent('1.300.000,00 D')
    expect(screen.getByTestId('ledger-closing')).toHaveTextContent('1.350.000,00 D')
    expect(screen.getByTestId('ledger-total-debit')).toHaveTextContent('100.000,00')
    expect(screen.getByTestId('ledger-total-credit')).toHaveTextContent('50.000,00')

    const venta = screen.getByText('Venta mostrador').closest('tr')!
    expect(within(venta).getByText('Cliente Mostrador')).toBeInTheDocument()
    expect(within(venta).getByText('1.400.000,00 D')).toBeInTheDocument()
    expect(within(venta).getByRole('link', { name: /Ver comprobante CC 3/ })).toHaveAttribute('href', '/polizas/e-3')
  })

  it('sin cuenta elegida pide buscarla y no consulta el mayor', async () => {
    const fetchMock = mockApi([
      { match: (u) => u.endsWith('/api/companies/c-acme'), body: co },
      { match: (u) => u.includes('/accounting-periods'), body: paged([febrero]) },
      { match: (u) => u.includes('/accounts'), body: paged([caja]) },
    ])

    renderAppAt('/libro-mayor')

    await waitFor(() => expect(screen.getByText('Elige una cuenta')).toBeInTheDocument())
    expect(calledUrls(fetchMock).some((u) => u.includes('/ledger'))).toBe(false)
  })
})
