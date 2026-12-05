import { screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { mockApi, paged, renderAppAt } from '../helpers/render-app'

const mx = { publicId: 'c-acme', name: 'Acme', countryCode: 'MX', isActive: true }
const line = (accountCode: string, accountName: string, debitAmount: number, creditAmount: number) => ({
  accountPublicId: `a-${accountCode}`, accountCode, accountName, costCenterPublicId: null, partyPublicId: null,
  currencyCode: 'MXN', debitAmount, creditAmount, description: null,
})
const detail = {
  publicId: 'je-1', voucherTypePublicId: 'vt-dia', voucherTypeCode: 'DIA', accountingPeriodPublicId: 'p-mar',
  accountingPeriodName: 'Marzo 2027', entryDate: '2027-03-15', sequenceNumber: 7, status: 'Posted',
  description: 'Venta de contado', sourceModule: null, sourceReference: null, reversalOfEntryPublicId: 'je-0',
  postedAt: '2027-03-15T18:00:00Z', postedBy: '7',
  // 0.1 + 0.2 en punto flotante no da 0.3: los totales deben sumarse en centavos.
  lines: [line('1105', 'Caja', 0.1, 0), line('1106', 'Bancos', 0.2, 0), line('4105', 'Ventas', 0, 0.3)],
}

const api = (detailResponse: { status?: number; body: unknown }) =>
  mockApi([
    { match: (u) => u.endsWith('/api/companies/c-acme'), body: mx },
    { match: (u) => u.includes('/accounting-periods'), body: paged([]) },
    { match: (u) => u.includes('/journal-entries/je-1'), ...detailResponse },
  ])

describe('Detalle de póliza', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('muestra cabecera, líneas con debe y haber, y totales cuadrados en centavos', async () => {
    api({ body: detail })

    renderAppAt('/polizas/je-1')

    await waitFor(() => expect(screen.getByRole('heading', { name: 'Póliza DIA 7' })).toBeInTheDocument())
    expect(screen.getByText('Venta de contado')).toBeInTheDocument()
    expect(screen.getByText('Marzo 2027')).toBeInTheDocument()
    expect(screen.getByText('Caja')).toBeInTheDocument()
    expect(screen.getByText('1105')).toBeInTheDocument()
    expect(screen.getByTestId('total-debit')).toHaveTextContent('0.30')
    expect(screen.getByTestId('total-credit')).toHaveTextContent('0.30')
    expect(screen.getByText('Cuadrada')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: /original/i })).toHaveAttribute('href', '/polizas/je-0')
  })

  it('un 404 dice "Póliza no encontrada"', async () => {
    api({ status: 404, body: { title: 'Asiento contable no encontrado' } })

    renderAppAt('/polizas/je-1')

    await waitFor(() => expect(screen.getByText('Póliza no encontrada')).toBeInTheDocument())
  })
})
