import { fireEvent, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { calledUrls, mockApi, paged, renderAppAt } from '../helpers/render-app'

const mx = { publicId: 'c-acme', name: 'Acme', countryCode: 'MX', isActive: true }
const marzo = { publicId: 'p-mar', name: 'Marzo 2027', startDate: '2027-03-01', endDate: '2027-03-31', status: 'Open', closedAt: null, closedBy: null }
const account = (publicId: string, code: string, name: string, requiresCostCenter = false) => ({
  publicId, code, name, nature: 'Debit', type: 'Asset', parentPublicId: null, allowsPosting: true, requiresCostCenter, requiresParty: false, isActive: true,
})
const grouping = { ...account('a-11', '11', 'Disponible'), allowsPosting: false }
const detail = {
  publicId: 'je-new', voucherTypePublicId: 'vt-dia', voucherTypeCode: 'DIA', accountingPeriodPublicId: 'p-mar', accountingPeriodName: 'Marzo 2027',
  entryDate: '2027-03-15', sequenceNumber: 1, status: 'Posted', description: 'Venta', sourceModule: null, sourceReference: null,
  reversalOfEntryPublicId: null, postedAt: '2027-03-15T00:00:00Z', postedBy: '1', lines: [],
}

const api = (postResponse: { status?: number; body: unknown } = { status: 201, body: { publicId: 'je-new' } }) =>
  mockApi([
    { match: (u) => u.endsWith('/api/companies/c-acme'), body: mx },
    { match: (u) => u.includes('/accounting-periods') && !u.includes('/recalculation'), body: paged([marzo]) },
    { match: (u) => u.includes('/recalculation'), body: {} },
    { match: (u) => u.includes('/voucher-types'), body: paged([{ publicId: 'vt-dia', code: 'DIA', name: 'Diario', numberingMode: 'Automatic', isActive: true }]) },
    { match: (u) => u.includes('/accounts?'), body: paged([grouping, account('a-1105', '1105', 'Caja'), account('a-4105', '4105', 'Ventas', true)]) },
    { match: (u) => u.includes('/cost-centers'), body: paged([{ publicId: 'cc-1', code: 'CC1', name: 'Ventas', isActive: true }]) },
    { match: (u) => u.includes('/parties'), body: paged([]) },
    { match: (u) => u.includes('/api/currencies'), body: paged([{ code: 'MXN', name: 'Peso mexicano', decimalPlaces: 2, isActive: true }, { code: 'USD', name: 'Dólar', decimalPlaces: 2, isActive: true }]) },
    { match: (u) => u.endsWith('/journal-entries/je-new'), body: detail },
    { match: (u) => u.endsWith('/journal-entries'), ...postResponse },
  ])

const fillHeader = async () => {
  await waitFor(() => expect(screen.getAllByRole('option', { name: '1105 · Caja' }).length).toBeGreaterThan(0))
  fireEvent.change(screen.getByLabelText('Descripción'), { target: { value: 'Venta de contado' } })
  fireEvent.change(screen.getByLabelText('Fecha'), { target: { value: '2027-03-15' } })
}

const setLine = (index: number, accountPublicId: string, debit: string, credit: string) => {
  fireEvent.change(screen.getByLabelText(`Cuenta de la línea ${index}`), { target: { value: accountPublicId } })
  fireEvent.change(screen.getByLabelText(`Debe de la línea ${index}`), { target: { value: debit } })
  fireEvent.change(screen.getByLabelText(`Haber de la línea ${index}`), { target: { value: credit } })
}

describe('Nueva póliza', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('solo ofrece cuentas que admiten movimientos y bloquea Contabilizar hasta que cuadre', async () => {
    api()
    renderAppAt('/polizas/nueva')
    await fillHeader()

    expect(screen.queryByRole('option', { name: '11 · Disponible' })).not.toBeInTheDocument()
    setLine(1, 'a-1105', '100.10', '')
    setLine(2, 'a-4105', '', '100.00')

    expect(screen.getByText('Diferencia: 0.10')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Contabilizar' })).toBeDisabled()

    fireEvent.change(screen.getByLabelText('Haber de la línea 2'), { target: { value: '100.10' } })
    // La cuenta 4105 exige centro de costo.
    expect(screen.getByRole('button', { name: 'Contabilizar' })).toBeDisabled()
    fireEvent.change(screen.getByLabelText('Centro de costo de la línea 2'), { target: { value: 'cc-1' } })

    expect(screen.getByText('Cuadrada')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Contabilizar' })).toBeEnabled()
  })

  it('una línea con debe y haber a la vez es inválida', async () => {
    api()
    renderAppAt('/polizas/nueva')
    await fillHeader()

    setLine(1, 'a-1105', '50', '50')

    expect(screen.getByText('Indica un importe en el debe o en el haber, no en ambos.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Contabilizar' })).toBeDisabled()
  })

  it('un 422 del backend se muestra en español sin perder lo capturado', async () => {
    api({ status: 422, body: { title: 'Asiento con varias monedas', detail: 'Todas las líneas de un asiento deben estar en la misma moneda.' } })
    renderAppAt('/polizas/nueva')
    await fillHeader()
    setLine(1, 'a-1105', '100', '')
    setLine(2, 'a-4105', '', '100')
    fireEvent.change(screen.getByLabelText('Centro de costo de la línea 2'), { target: { value: 'cc-1' } })

    fireEvent.click(screen.getByRole('button', { name: 'Contabilizar' }))

    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Todas las líneas de un asiento deben estar en la misma moneda.'))
    expect(screen.getByLabelText('Descripción')).toHaveValue('Venta de contado')
  })

  it('al contabilizar manda la póliza, recalcula los saldos de sus cuentas y abre el detalle', async () => {
    const fetchMock = api()
    renderAppAt('/polizas/nueva')
    await fillHeader()
    setLine(1, 'a-1105', '100', '')
    setLine(2, 'a-4105', '', '100')
    fireEvent.change(screen.getByLabelText('Centro de costo de la línea 2'), { target: { value: 'cc-1' } })

    fireEvent.click(screen.getByRole('button', { name: 'Contabilizar' }))

    await waitFor(() => expect(screen.getByRole('heading', { name: 'Póliza DIA 1' })).toBeInTheDocument())
    const post = fetchMock.mock.calls.find((c) => String(c[0]).endsWith('/journal-entries'))!
    expect(JSON.parse(post[1].body)).toEqual({
      voucherTypePublicId: 'vt-dia',
      accountingPeriodPublicId: 'p-mar',
      entryDate: '2027-03-15',
      description: 'Venta de contado',
      lines: [
        { accountPublicId: 'a-1105', costCenterPublicId: null, partyPublicId: null, currencyCode: 'MXN', debitAmount: 100, creditAmount: 0, description: null },
        { accountPublicId: 'a-4105', costCenterPublicId: 'cc-1', partyPublicId: null, currencyCode: 'MXN', debitAmount: 0, creditAmount: 100, description: null },
      ],
    })
    expect(calledUrls(fetchMock)).toContain('/api/companies/c-acme/accounting-periods/p-mar/accounts/a-1105/balance-snapshot/recalculation')
    expect(calledUrls(fetchMock)).toContain('/api/companies/c-acme/accounting-periods/p-mar/accounts/a-4105/balance-snapshot/recalculation')
  })
})

describe('Nueva póliza por rol', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('un Viewer no ve el botón de alta ni puede capturar', async () => {
    api()
    renderAppAt('/polizas/nueva', 2)

    expect(await screen.findByText('Tu rol en esta empresa solo permite consultar.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Nueva póliza' })).not.toBeInTheDocument()
  })
})
