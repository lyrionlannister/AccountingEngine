import { fireEvent, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { calledUrls, mockApi, paged, renderAppAt } from '../helpers/render-app'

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

const reversed = { ...detail, publicId: 'je-2', sequenceNumber: 8, description: 'Reversa de póliza DIA 7', reversalOfEntryPublicId: 'je-1' }

const reverseApi = (reversalResponse: { status?: number; body: unknown }) =>
  mockApi([
    { match: (u) => u.endsWith('/api/companies/c-acme'), body: mx },
    { match: (u) => u.includes('/recalculation'), body: {} },
    { match: (u) => u.includes('/accounting-periods'), body: paged([]) },
    { match: (u) => u.endsWith('/journal-entries/je-1/reversal'), ...reversalResponse },
    { match: (u) => u.endsWith('/journal-entries/je-1'), body: { ...detail, reversalOfEntryPublicId: null } },
    { match: (u) => u.endsWith('/journal-entries/je-2'), body: reversed },
  ])

describe('Reversa de póliza', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('revierte, recalcula los saldos de sus cuentas y abre la póliza nueva', async () => {
    const fetchMock = reverseApi({ status: 201, body: { publicId: 'je-2' } })
    renderAppAt('/polizas/je-1')

    fireEvent.click(await screen.findByRole('button', { name: 'Reversar' }))
    expect(screen.getByLabelText('Descripción')).toHaveValue('Reversa de póliza DIA 7')
    expect(screen.getByLabelText('Fecha')).toHaveValue('2027-03-15')
    fireEvent.click(screen.getByRole('button', { name: 'Confirmar reversa' }))

    await waitFor(() => expect(screen.getByRole('heading', { name: 'Póliza DIA 8' })).toBeInTheDocument())
    const post = fetchMock.mock.calls.find((c) => String(c[0]).endsWith('/reversal'))!
    expect(JSON.parse(post[1].body)).toEqual({ entryDate: '2027-03-15', description: 'Reversa de póliza DIA 7' })
    expect(calledUrls(fetchMock)).toContain('/api/companies/c-acme/accounting-periods/p-mar/accounts/a-1105/balance-snapshot/recalculation')
  })

  it('un error del backend se muestra dentro del diálogo', async () => {
    reverseApi({ status: 409, body: { title: 'El asiento ya fue revertido', detail: 'Este asiento contable ya tiene una reversión registrada; no se puede revertir dos veces.' } })
    renderAppAt('/polizas/je-1')

    fireEvent.click(await screen.findByRole('button', { name: 'Reversar' }))
    fireEvent.click(screen.getByRole('button', { name: 'Confirmar reversa' }))

    const dialog = await screen.findByRole('dialog')
    await waitFor(() => expect(dialog).toHaveTextContent('no se puede revertir dos veces'))
  })

  it.each([
    ['Viewer', 2, 'Posted'],
    ['borrador', 0, 'Draft'],
    ['anulada', 0, 'Voided'],
  ])('no se ofrece a %s', async (_case, role, status) => {
    mockApi([
      { match: (u) => u.endsWith('/api/companies/c-acme'), body: mx },
      { match: (u) => u.includes('/accounting-periods'), body: paged([]) },
      { match: (u) => u.endsWith('/journal-entries/je-1'), body: { ...detail, status } },
    ])

    renderAppAt('/polizas/je-1', role as number)

    await screen.findByRole('heading', { name: 'Póliza DIA 7' })
    expect(screen.queryByRole('button', { name: 'Reversar' })).not.toBeInTheDocument()
  })
})

