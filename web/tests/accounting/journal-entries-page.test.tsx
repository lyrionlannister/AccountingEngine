import { fireEvent, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { calledUrls, chooseOption, mockApi, paged, renderAppAt } from '../helpers/render-app'

const mx = { publicId: 'c-acme', name: 'Acme', countryCode: 'MX', isActive: true }
const marzo = { publicId: 'p-mar', name: 'Marzo 2027', startDate: '2027-03-01', endDate: '2027-03-31', status: 'Open', closedAt: null, closedBy: null }
const venta = {
  publicId: 'je-1', voucherTypeCode: 'DIA', entryDate: '2027-03-15', sequenceNumber: 7, status: 'Posted',
  description: 'Venta de contado', sourceModule: null, sourceReference: null,
}
const detail = {
  ...venta, voucherTypePublicId: 'vt-dia', accountingPeriodPublicId: 'p-mar', accountingPeriodName: 'Marzo 2027',
  reversalOfEntryPublicId: null, postedAt: '2027-03-15T00:00:00Z', postedBy: '1', lines: [],
}
const dia = { publicId: 'vt-dia', code: 'DIA', name: 'Diario', numberingMode: 'Automatic', isActive: true }

const api = (entries = [venta]) =>
  mockApi([
    { match: (u) => u.endsWith('/api/companies/c-acme'), body: mx },
    { match: (u) => u.includes('/accounting-periods'), body: paged([marzo]) },
    { match: (u) => u.includes('/voucher-types'), body: paged([dia]) },
    { match: (u) => u.endsWith('/journal-entries/je-1'), body: detail },
    { match: (u) => u.includes('/journal-entries'), body: paged(entries) },
  ])

describe('Lista de pólizas', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('pide las pólizas del período en curso y las muestra', async () => {
    const fetchMock = api()

    renderAppAt('/polizas')

    await waitFor(() => expect(screen.getByText('Venta de contado')).toBeInTheDocument())
    expect(screen.getByRole('heading', { name: 'Pólizas' })).toBeInTheDocument()
    expect(screen.getByRole('cell', { name: 'Contabilizada' })).toBeInTheDocument()
    expect(calledUrls(fetchMock)).toContain('/api/companies/c-acme/journal-entries?page=1&pageSize=50&period=p-mar&order=desc')
  })

  it('el filtro de estado y la búsqueda llegan al API', async () => {
    const fetchMock = api()
    renderAppAt('/polizas')
    await waitFor(() => expect(screen.getByText('Venta de contado')).toBeInTheDocument())

    fireEvent.change(screen.getByLabelText('Estado'), { target: { value: 'Draft' } })
    await waitFor(() =>
      expect(calledUrls(fetchMock)).toContain('/api/companies/c-acme/journal-entries?page=1&pageSize=50&period=p-mar&status=Draft&order=desc'),
    )

    fireEvent.change(screen.getByLabelText('Buscar'), { target: { value: 'renta' } })
    fireEvent.submit(screen.getByRole('search'))
    await waitFor(() =>
      expect(calledUrls(fetchMock)).toContain(
        '/api/companies/c-acme/journal-entries?page=1&pageSize=50&period=p-mar&status=Draft&q=renta&order=desc',
      ),
    )
  })

  it('clic en una fila lleva al detalle', async () => {
    api()
    renderAppAt('/polizas')
    await waitFor(() => expect(screen.getByText('Venta de contado')).toBeInTheDocument())

    fireEvent.click(screen.getByText('Venta de contado'))

    expect(await screen.findByRole('heading', { name: 'Póliza DIA 7' })).toBeInTheDocument()
  })

  it('sin pólizas lo dice', async () => {
    api([])

    renderAppAt('/polizas')

    await waitFor(() => expect(screen.getByText('No hay pólizas con estos filtros.')).toBeInTheDocument())
  })
})

describe('Pólizas: filtros', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('filtra por cuenta y rango de fechas, valida el rango y limpia sin perder el período', async () => {
    const caja = { publicId: 'a-1105', code: '1105', name: 'Caja', nature: 'Debit', type: 'Asset', parentPublicId: null, allowsPosting: true, requiresCostCenter: false, requiresParty: false, isActive: true }
    const fetchMock = mockApi([
      { match: (u) => u.endsWith('/api/companies/c-acme'), body: { publicId: 'c-acme', name: 'Acme', countryCode: 'MX', isActive: true } },
      { match: (u) => u.includes('/accounting-periods'), body: paged([marzo]) },
      { match: (u) => u.includes('/voucher-types'), body: paged([dia]) },
      { match: (u) => u.includes('/accounts?'), body: paged([caja]) },
      { match: (u) => u.includes('/journal-entries'), body: paged([]) },
    ])
    renderAppAt('/polizas')
    await screen.findByText(/0 pólizas/)

    await chooseOption('Cuenta', '1105 · Caja', 'caja')
    fireEvent.change(screen.getByLabelText('Desde'), { target: { value: '2027-03-10' } })
    await waitFor(() =>
      expect(calledUrls(fetchMock)).toContain('/api/companies/c-acme/journal-entries?page=1&pageSize=50&period=p-mar&account=a-1105&from=2027-03-10&order=desc'),
    )

    const before = calledUrls(fetchMock).length
    fireEvent.change(screen.getByLabelText('Hasta'), { target: { value: '2027-03-01' } })
    expect(screen.getByText('"Hasta" es anterior a "Desde".')).toBeInTheDocument()
    expect(calledUrls(fetchMock).filter((u) => u.includes('to=2027-03-01'))).toEqual([])
    expect(calledUrls(fetchMock).length).toBe(before)

    fireEvent.click(screen.getByRole('button', { name: 'Limpiar filtros' }))
    await waitFor(() => expect(screen.getByLabelText('Desde')).toHaveValue(''))
    expect(screen.getByRole('combobox', { name: 'Cuenta' })).toHaveValue('Todas las cuentas')
    expect(screen.queryByRole('button', { name: 'Limpiar filtros' })).not.toBeInTheDocument()
  })
})
