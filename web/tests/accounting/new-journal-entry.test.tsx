import { fireEvent, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { accountRoutes, calledUrls, chooseOption, mockApi, paged, renderAppAt } from '../helpers/render-app'

const mx = { publicId: 'c-acme', name: 'Acme', countryCode: 'MX', isActive: true }
const marzo = { publicId: 'p-mar', name: 'Marzo 2027', startDate: '2027-03-01', endDate: '2027-03-31', status: 'Open', closedAt: null, closedBy: null }
const account = (publicId: string, code: string, name: string, requiresCostCenter = false) => ({
  publicId, code, name, nature: 'Debit', type: 'Asset', parentPublicId: null, allowsPosting: true, requiresCostCenter, requiresParty: false, isActive: true,
})
const grouping = { ...account('a-11', '11', 'Disponible'), allowsPosting: false }
const caja = account('a-1105', '1105', 'Caja')
const ventas = account('a-4105', '4105', 'Ventas', true)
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
    { match: (u) => u.includes('/accounts?'), body: paged([grouping, caja, ventas]) },
    ...accountRoutes([caja, ventas]),
    { match: (u) => u.includes('/cost-centers'), body: paged([{ publicId: 'cc-1', code: 'CC1', name: 'Ventas', isActive: true }]) },
    { match: (u) => u.includes('/parties'), body: paged([]) },
    { match: (u) => u.includes('/api/currencies'), body: paged([{ code: 'MXN', name: 'Peso mexicano', decimalPlaces: 2, isActive: true }, { code: 'USD', name: 'Dólar', decimalPlaces: 2, isActive: true }]) },
    { match: (u) => u.endsWith('/journal-entries/je-new'), body: detail },
    { match: (u) => u.endsWith('/journal-entries'), ...postResponse },
  ])

const fillHeader = async () => {
  await waitFor(() => expect(screen.getByRole('combobox', { name: 'Cuenta de la línea 1' })).toBeInTheDocument())
  fireEvent.change(screen.getByLabelText('Descripción'), { target: { value: 'Venta de contado' } })
  fireEvent.change(screen.getByLabelText('Fecha'), { target: { value: '2027-03-15' } })
}

const setLine = async (index: number, accountLabel: string, debit: string, credit: string) => {
  await chooseOption(`Cuenta de la línea ${index}`, accountLabel)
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

    fireEvent.focus(screen.getByRole('combobox', { name: 'Cuenta de la línea 1' }))
    await screen.findByRole('option', { name: '1105 · Caja' })
    expect(screen.queryByRole('option', { name: '11 · Disponible' })).not.toBeInTheDocument()
    fireEvent.blur(screen.getByRole('combobox', { name: 'Cuenta de la línea 1' }))
    await setLine(1, '1105 · Caja', '100.10', '')
    await setLine(2, '4105 · Ventas', '', '100.00')

    expect(screen.getByText('Diferencia: 0.10')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Contabilizar' })).toBeDisabled()

    fireEvent.change(screen.getByLabelText('Haber de la línea 2'), { target: { value: '100.10' } })
    // La cuenta 4105 exige centro de costo.
    expect(screen.getByRole('button', { name: 'Contabilizar' })).toBeDisabled()
    await chooseOption('Centro de costo de la línea 2', 'CC1 · Ventas')

    expect(screen.getByText('Cuadrada')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Contabilizar' })).toBeEnabled()
  })

  it('una línea con debe y haber a la vez es inválida', async () => {
    api()
    renderAppAt('/polizas/nueva')
    await fillHeader()

    await setLine(1, '1105 · Caja', '50', '50')

    expect(screen.getByText('Indica un importe en el debe o en el haber, no en ambos.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Contabilizar' })).toBeDisabled()
  })

  it('un 422 del backend se muestra en español sin perder lo capturado', async () => {
    api({ status: 422, body: { title: 'Asiento con varias monedas', detail: 'Todas las líneas de un asiento deben estar en la misma moneda.' } })
    renderAppAt('/polizas/nueva')
    await fillHeader()
    await setLine(1, '1105 · Caja', '100', '')
    await setLine(2, '4105 · Ventas', '', '100')
    await chooseOption('Centro de costo de la línea 2', 'CC1 · Ventas')

    fireEvent.click(screen.getByRole('button', { name: 'Contabilizar' }))

    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Todas las líneas de un asiento deben estar en la misma moneda.'))
    expect(screen.getByLabelText('Descripción')).toHaveValue('Venta de contado')
  })

  it('al contabilizar manda la póliza y abre el detalle, sin pedir recálculos (el API ya los hace)', async () => {
    const fetchMock = api()
    renderAppAt('/polizas/nueva')
    await fillHeader()
    await setLine(1, '1105 · Caja', '100', '')
    await setLine(2, '4105 · Ventas', '', '100')
    await chooseOption('Centro de costo de la línea 2', 'CC1 · Ventas')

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
    expect(calledUrls(fetchMock).some((u) => u.includes('/recalculation'))).toBe(false)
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

describe('Nueva póliza: integridad de captura', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('"100,50" se rechaza con la regla de la coma y nunca se envía como 10050', async () => {
    const fetchMock = api()
    renderAppAt('/polizas/nueva')
    await fillHeader()
    await setLine(1, '1105 · Caja', '100,50', '')
    await setLine(2, '4105 · Ventas', '', '10050')
    await chooseOption('Centro de costo de la línea 2', 'CC1 · Ventas')

    expect(screen.getByText('Debe: Usa punto para los decimales (100.50). La coma solo separa miles: 1,500.50.')).toBeInTheDocument()
    expect(screen.getByLabelText('Debe de la línea 1')).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByRole('button', { name: 'Contabilizar' })).toBeDisabled()
    fireEvent.submit(screen.getByRole('button', { name: 'Contabilizar' }).closest('form')!)
    expect(fetchMock.mock.calls.some((c) => String(c[0]).endsWith('/journal-entries'))).toBe(false)

    fireEvent.change(screen.getByLabelText('Debe de la línea 1'), { target: { value: '100.50' } })
    fireEvent.change(screen.getByLabelText('Haber de la línea 2'), { target: { value: '100.50' } })
    expect(screen.getByText('Cuadrada')).toBeInTheDocument()
  })

  it('con más de 100 cuentas, una de la segunda página se puede buscar y elegir', async () => {
    const many = Array.from({ length: 150 }, (_, i) => account(`a-${5000 + i}`, String(5000 + i), `Gasto ${i + 1}`))
    mockApi([
      { match: (u) => u.endsWith('/api/companies/c-acme'), body: mx },
      { match: (u) => u.includes('/accounting-periods'), body: paged([marzo]) },
      { match: (u) => u.includes('/voucher-types'), body: paged([{ publicId: 'vt-dia', code: 'DIA', name: 'Diario', numberingMode: 'Automatic', isActive: true }]) },
      { match: (u) => u.includes('/accounts?') && u.includes('page=1&'), body: paged(many.slice(0, 100), 150, 1, 100) },
      { match: (u) => u.includes('/accounts?') && u.includes('page=2&'), body: paged(many.slice(100), 150, 2, 100) },
      { match: (u) => u.includes('/cost-centers'), body: paged([]) },
      { match: (u) => u.includes('/parties'), body: paged([]) },
      { match: (u) => u.includes('/api/currencies'), body: paged([{ code: 'MXN', name: 'Peso mexicano', decimalPlaces: 2, isActive: true }]) },
    ])
    renderAppAt('/polizas/nueva')

    await chooseOption('Cuenta de la línea 1', '5130 · Gasto 131', 'gasto 131')

    expect(screen.getByRole('combobox', { name: 'Cuenta de la línea 1' })).toHaveValue('5130 · Gasto 131')
  })

  it('si un catálogo no carga lo avisa con el motivo, y al reintentar el aviso desaparece', async () => {
    let accountsFail = true
    const routes = [
      { match: (u: string) => u.endsWith('/api/companies/c-acme'), body: () => mx },
      { match: (u: string) => u.includes('/accounting-periods'), body: () => paged([marzo]) },
      { match: (u: string) => u.includes('/voucher-types'), body: () => paged([]) },
      { match: (u: string) => u.includes('/cost-centers'), body: () => paged([]) },
      { match: (u: string) => u.includes('/parties'), body: () => paged([]) },
      { match: (u: string) => u.includes('/api/currencies'), body: () => paged([]) },
    ]
    vi.stubGlobal(
      'fetch',
      vi.fn().mockImplementation(async (url: string) => {
        if (url.includes('/accounts?')) {
          return accountsFail ? new Response('<html>Bad Gateway</html>', { status: 502 }) : new Response(JSON.stringify(paged([caja])), { status: 200 })
        }
        const route = routes.find((r) => r.match(url))
        return new Response(JSON.stringify(route ? route.body() : { title: 'No encontrado' }), { status: route ? 200 : 404 })
      }),
    )
    renderAppAt('/polizas/nueva')

    const alert = await screen.findByText(/No se pudo cargar el catálogo de cuentas/)
    expect(alert.closest('[role="alert"]')).toHaveTextContent('código 502')
    accountsFail = false
    fireEvent.click(screen.getByRole('button', { name: 'Reintentar' }))

    await waitFor(() => expect(screen.queryByText(/No se pudo cargar el catálogo/)).not.toBeInTheDocument())
    await chooseOption('Cuenta de la línea 1', '1105 · Caja', '1105')
  })

  it('una cuenta desactivada mientras se capturaba detiene el envío y se nombra', async () => {
    const fetchMock = mockApi([
      { match: (u) => u.endsWith('/api/companies/c-acme'), body: mx },
      { match: (u) => u.includes('/accounting-periods'), body: paged([marzo]) },
      { match: (u) => u.includes('/voucher-types'), body: paged([{ publicId: 'vt-dia', code: 'DIA', name: 'Diario', numberingMode: 'Automatic', isActive: true }]) },
      { match: (u) => u.includes('/accounts?'), body: paged([caja, ventas]) },
      { match: (u) => u.endsWith('/accounts/a-1105'), body: caja },
      { match: (u) => u.endsWith('/accounts/a-4105'), body: { ...ventas, isActive: false } },
      { match: (u) => u.includes('/cost-centers'), body: paged([{ publicId: 'cc-1', code: 'CC1', name: 'Ventas', isActive: true }]) },
      { match: (u) => u.includes('/parties'), body: paged([]) },
      { match: (u) => u.includes('/api/currencies'), body: paged([{ code: 'MXN', name: 'Peso mexicano', decimalPlaces: 2, isActive: true }]) },
    ])
    renderAppAt('/polizas/nueva')
    await fillHeader()
    await setLine(1, '1105 · Caja', '100', '')
    await setLine(2, '4105 · Ventas', '', '100')
    await chooseOption('Centro de costo de la línea 2', 'CC1 · Ventas')

    fireEvent.click(screen.getByRole('button', { name: 'Contabilizar' }))

    await waitFor(() =>
      expect(screen.getByRole('alert')).toHaveTextContent('La cuenta 4105 · Ventas ya no está activa o no admite movimientos. Elige otra en su línea; no se contabilizó nada.'),
    )
    expect(fetchMock.mock.calls.some((c) => String(c[0]).endsWith('/journal-entries'))).toBe(false)
    expect(screen.getByText('Elige la cuenta.')).toBeInTheDocument()
  })
})
