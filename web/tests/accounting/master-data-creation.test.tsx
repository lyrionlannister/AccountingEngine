import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { chooseOption, mockApi, paged, postedBody, renderAppAt } from '../helpers/render-app'

const mx = { publicId: 'c-acme', name: 'Acme', countryCode: 'MX', isActive: true }
const enero = { publicId: 'p-ene', name: 'Enero 2027', startDate: '2027-01-01', endDate: '2027-01-31', status: 'Open', closedAt: null, closedBy: null }
const account = (publicId: string, code: string, name: string, allowsPosting = true) => ({
  publicId, code, name, nature: 'Debit', type: 'Asset', parentPublicId: null, allowsPosting, requiresCostCenter: false, requiresParty: false, isActive: true,
})

describe('Altas de maestros', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('un administrador da de alta un centro de costo y la lista se recarga', async () => {
    let created = false
    const fetchMock = vi.fn().mockImplementation(async (url: string, init?: RequestInit) => {
      const ok = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status })
      if (url.includes('/cost-centers') && init?.method === 'POST') {
        created = true
        return ok({ publicId: 'cc-2', code: 'CC2', name: 'Logística', isActive: true }, 201)
      }
      if (url.includes('/cost-centers')) return ok(paged(created ? [{ publicId: 'cc-2', code: 'CC2', name: 'Logística', isActive: true }] : []))
      if (url.includes('/accounting-periods')) return ok(paged([]))
      return ok({ title: 'No encontrado' }, 404)
    })
    vi.stubGlobal('fetch', fetchMock)
    renderAppAt('/maestros')

    fireEvent.click(await screen.findByRole('button', { name: 'Nuevo centro de costo' }))
    fireEvent.change(screen.getByLabelText('Código'), { target: { value: ' CC2 ' } })
    fireEvent.change(screen.getByLabelText('Nombre'), { target: { value: 'Logística' } })
    fireEvent.click(screen.getByRole('button', { name: 'Guardar' }))

    await waitFor(() => expect(screen.getByRole('table')).toHaveTextContent('Logística'))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(postedBody(fetchMock, '/cost-centers')).toEqual({ code: 'CC2', name: 'Logística' })
  })

  it('un tipo de comprobante manual se da de alta con su numeración y un código repetido se explica', async () => {
    const fetchMock = mockApi([
      { match: (u, m) => u.endsWith('/voucher-types') && m === 'POST', status: 409, body: { title: 'Código duplicado', detail: 'Ya existe un tipo de comprobante con el código ING.' } },
      { match: (u) => u.includes('/voucher-types'), body: paged([]) },
      { match: (u) => u.includes('/accounting-periods'), body: paged([]) },
    ])
    renderAppAt('/maestros?tab=voucher-types')

    fireEvent.click(await screen.findByRole('button', { name: 'Nuevo tipo de comprobante' }))
    fireEvent.change(screen.getByLabelText('Código'), { target: { value: 'ING' } })
    fireEvent.change(screen.getByLabelText('Nombre'), { target: { value: 'Ingresos' } })
    fireEvent.change(screen.getByLabelText('Numeración'), { target: { value: 'Manual' } })
    fireEvent.click(screen.getByRole('button', { name: 'Guardar' }))

    const dialog = await screen.findByRole('dialog')
    await waitFor(() => expect(dialog).toHaveTextContent('Ya existe un tipo de comprobante con el código ING.'))
    expect(postedBody(fetchMock, '/voucher-types')).toEqual({ code: 'ING', name: 'Ingresos', numberingMode: 'Manual' })
  })

  it('un Contador no ve el botón de alta', async () => {
    mockApi([
      { match: (u) => u.includes('/cost-centers'), body: paged([]) },
      { match: (u) => u.includes('/accounting-periods'), body: paged([]) },
    ])
    renderAppAt('/maestros', 1)

    await screen.findByText('No hay registros.')
    expect(screen.queryByRole('button', { name: 'Nuevo centro de costo' })).not.toBeInTheDocument()
  })

  it('alta de cuenta: cuelga de una agrupación, sugiere la naturaleza y muestra el error de campo del API', async () => {
    const fetchMock = mockApi([
      { match: (u, m) => u.endsWith('/accounts') && m === 'POST', status: 400, body: { title: 'Datos inválidos', errors: { Code: ['El código admite como máximo 50 caracteres.'] } } },
      { match: (u) => u.includes('/accounts?'), body: paged([account('a-11', '11', 'Disponible', false), account('a-1101', '1101', 'Caja')]) },
      { match: (u) => u.includes('/accounting-periods'), body: paged([]) },
    ])
    renderAppAt('/cuentas')

    fireEvent.click(await screen.findByRole('button', { name: 'Nueva cuenta' }))
    const dialog = screen.getByRole('dialog')
    fireEvent.change(within(dialog).getByLabelText('Código'), { target: { value: '2101' } })
    fireEvent.change(within(dialog).getByLabelText('Nombre'), { target: { value: 'Proveedores' } })
    fireEvent.change(within(dialog).getByLabelText('Tipo'), { target: { value: 'Liability' } })
    expect(within(dialog).getByLabelText('Naturaleza')).toHaveValue('Credit')
    await chooseOption('Cuenta de agrupación', '11 · Disponible', 'dispon')
    fireEvent.click(screen.getByLabelText('Exige tercero en cada movimiento'))
    fireEvent.click(screen.getByRole('button', { name: 'Guardar cuenta' }))

    await waitFor(() => expect(screen.getByText('El código admite como máximo 50 caracteres.')).toBeInTheDocument())
    expect(postedBody(fetchMock, '/accounts')).toEqual({
      code: '2101', name: 'Proveedores', nature: 'Credit', type: 'Liability', parentPublicId: 'a-11',
      allowsPosting: true, requiresCostCenter: false, requiresParty: true,
    })
  })

  it('el selector de agrupación no ofrece cuentas que admiten movimientos', async () => {
    mockApi([
      { match: (u) => u.includes('/accounts?'), body: paged([account('a-11', '11', 'Disponible', false), account('a-1101', '1101', 'Caja')]) },
      { match: (u) => u.includes('/accounting-periods'), body: paged([]) },
    ])
    renderAppAt('/cuentas')

    fireEvent.click(await screen.findByRole('button', { name: 'Nueva cuenta' }))
    fireEvent.focus(screen.getByRole('combobox', { name: 'Cuenta de agrupación' }))
    await screen.findByRole('option', { name: '11 · Disponible' })
    expect(screen.queryByRole('option', { name: '1101 · Caja' })).not.toBeInTheDocument()
  })

  it('nuevo período: propone el mes siguiente al último, avisa si se cruza y al crearlo lo deja como período en curso', async () => {
    let created = false
    const febrero = { publicId: 'p-feb', name: 'Febrero 2027', startDate: '2027-02-01', endDate: '2027-02-28', status: 'Open', closedAt: null, closedBy: null }
    const fetchMock = vi.fn().mockImplementation(async (url: string, init?: RequestInit) => {
      const ok = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status })
      if (url.endsWith('/accounting-periods') && init?.method === 'POST') {
        created = true
        return ok(febrero, 201)
      }
      if (url.includes('/accounting-periods')) return ok(paged(created ? [enero, febrero] : [enero]))
      if (url.includes('/fiscal-year-closings')) return ok([])
      return ok({ title: 'No encontrado' }, 404)
    })
    vi.stubGlobal('fetch', fetchMock)
    renderAppAt('/periodos')

    fireEvent.click(await screen.findByRole('button', { name: 'Nuevo período' }))
    const dialog = screen.getByRole('dialog')
    expect(within(dialog).getByLabelText('Nombre')).toHaveValue('Febrero 2027')
    expect(within(dialog).getByLabelText('Inicio')).toHaveValue('2027-02-01')
    expect(within(dialog).getByLabelText('Fin')).toHaveValue('2027-02-28')

    fireEvent.change(within(dialog).getByLabelText('Inicio'), { target: { value: '2027-01-15' } })
    expect(within(dialog).getByText('Se cruza con Enero 2027: los períodos no pueden solaparse.')).toBeInTheDocument()
    expect(within(dialog).getByRole('button', { name: 'Crear período' })).toBeDisabled()
    fireEvent.change(within(dialog).getByLabelText('Inicio'), { target: { value: '2027-02-01' } })
    fireEvent.click(within(dialog).getByRole('button', { name: 'Crear período' }))

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    await waitFor(() => expect(screen.getByRole('table')).toHaveTextContent('Febrero 2027'))
    expect(postedBody(fetchMock, '/accounting-periods')).toEqual({ name: 'Febrero 2027', startDate: '2027-02-01', endDate: '2027-02-28' })
    expect(sessionStorage.getItem('accounting-engine.current-period.c-acme')).toBe('p-feb')
  })

  it('póliza con tipo de comprobante manual: pide el folio y lo envía', async () => {
    const caja = account('a-1105', '1105', 'Caja')
    const bancos = account('a-1102', '1102', 'Bancos')
    const fetchMock = mockApi([
      { match: (u) => u.endsWith('/api/companies/c-acme'), body: mx },
      { match: (u) => u.includes('/accounting-periods'), body: paged([enero]) },
      { match: (u) => u.includes('/voucher-types'), body: paged([{ publicId: 'vt-ing', code: 'ING', name: 'Ingresos', numberingMode: 'Manual', isActive: true }]) },
      { match: (u) => u.includes('/accounts?'), body: paged([caja, bancos]) },
      { match: (u) => u.endsWith('/accounts/a-1105'), body: caja },
      { match: (u) => u.endsWith('/accounts/a-1102'), body: bancos },
      { match: (u) => u.includes('/cost-centers'), body: paged([]) },
      { match: (u) => u.includes('/parties'), body: paged([]) },
      { match: (u) => u.includes('/api/currencies'), body: paged([{ code: 'MXN', name: 'Peso mexicano', decimalPlaces: 2, isActive: true }]) },
      { match: (u, m) => u.endsWith('/journal-entries') && m === 'POST', status: 201, body: { publicId: 'je-9' } },
    ])
    renderAppAt('/polizas/nueva')

    const folio = await screen.findByLabelText('Folio')
    fireEvent.change(screen.getByLabelText('Descripción'), { target: { value: 'Cobro' } })
    fireEvent.change(screen.getByLabelText('Fecha'), { target: { value: '2027-01-10' } })
    await chooseOption('Cuenta de la línea 1', '1105 · Caja')
    fireEvent.change(screen.getByLabelText('Debe de la línea 1'), { target: { value: '10' } })
    await chooseOption('Cuenta de la línea 2', '1102 · Bancos')
    fireEvent.change(screen.getByLabelText('Haber de la línea 2'), { target: { value: '10' } })
    expect(screen.getByRole('button', { name: 'Contabilizar' })).toBeDisabled()

    fireEvent.change(folio, { target: { value: '0' } })
    expect(screen.getByText('El folio es un número entero mayor que cero.')).toBeInTheDocument()
    fireEvent.change(folio, { target: { value: '15' } })
    fireEvent.click(screen.getByRole('button', { name: 'Contabilizar' }))

    await waitFor(() => expect(postedBody(fetchMock, '/journal-entries')).toMatchObject({ voucherTypePublicId: 'vt-ing', sequenceNumber: 15 }))
  })
})
