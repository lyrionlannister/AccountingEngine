import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { mockApi, paged, renderAppAt } from '../helpers/render-app'

const noviembre = { publicId: 'p-nov', name: 'Noviembre 2027', startDate: '2027-11-01', endDate: '2027-11-30', status: 'Closed', closedAt: '2027-12-02T00:00:00Z', closedBy: '7' }
const diciembre = { publicId: 'p-dic', name: 'Diciembre 2027', startDate: '2027-12-01', endDate: '2027-12-31', status: 'Open', closedAt: null, closedBy: null }
const enero28 = { publicId: 'p-ene28', name: 'Enero 2028', startDate: '2028-01-01', endDate: '2028-01-31', status: 'Open', closedAt: null, closedBy: null }
const account = (publicId: string, code: string, name: string, type: string, allowsPosting = true) => ({
  publicId, code, name, nature: 'Credit', type, parentPublicId: null, allowsPosting, requiresCostCenter: false, requiresParty: false, isActive: true,
})
const accounts = [
  account('a-3', '3', 'Capital contable', 'Equity', false),
  account('a-3205', '3205', 'Utilidad acumulada', 'Equity'),
  account('a-4105', '4105', 'Ventas', 'Revenue'),
]
const voucherTypes = [
  { publicId: 'vt-dia', code: 'DIA', name: 'Diario', numberingMode: 'Automatic', isActive: true },
  { publicId: 'vt-man', code: 'MAN', name: 'Manual', numberingMode: 'Manual', isActive: true },
]
const closing2026 = {
  publicId: 'fy-2026', year: 2026, retainedEarningsAccountPublicId: 'a-3205', retainedEarningsAccountCode: '3205',
  accountingPeriodPublicId: 'p-dic26', closedAt: '2027-01-05T00:00:00Z', closedBy: '7', journalEntryPublicIds: ['je-1'],
}

const routes = (closings: unknown[] = []) => [
  { match: (u: string) => u.includes('/fiscal-year-closings'), body: closings },
  { match: (u: string) => u.includes('/accounting-periods'), body: paged([noviembre, diciembre, enero28]) },
  { match: (u: string) => u.includes('/accounts?'), body: paged(accounts) },
  { match: (u: string) => u.includes('/voucher-types'), body: paged(voucherTypes) },
]

describe('Cierre de ejercicio', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('lista los ejercicios cerrados', async () => {
    mockApi(routes([closing2026]))
    renderAppAt('/periodos')

    await waitFor(() => expect(screen.getByText('Ejercicio 2026')).toBeInTheDocument())
    expect(screen.getByText(/3205/)).toBeInTheDocument()
  })

  it('un Admin cierra el ejercicio con la cuenta de utilidad y un tipo de comprobante automático', async () => {
    let closed = false
    const fetchMock = vi.fn().mockImplementation(async (url: string, init?: RequestInit) => {
      if (url.endsWith('/fiscal-year-closings') && init?.method === 'POST') {
        closed = true
        return new Response(JSON.stringify({ ...closing2026, publicId: 'fy-2027', year: 2027 }), { status: 201 })
      }
      if (url.includes('/fiscal-year-closings')) {
        return new Response(JSON.stringify(closed ? [{ ...closing2026, publicId: 'fy-2027', year: 2027 }] : []), { status: 200 })
      }
      const route = routes().find((r) => r.match(url))
      return new Response(JSON.stringify(route?.body ?? { title: 'No encontrado' }), { status: route ? 200 : 404 })
    })
    vi.stubGlobal('fetch', fetchMock)
    renderAppAt('/periodos')

    fireEvent.click(await screen.findByRole('button', { name: 'Cerrar ejercicio' }))
    const dialog = screen.getByRole('dialog')

    // Solo años con períodos abiertos; solo cuentas de capital que admiten movimientos; solo numeración automática.
    const year = within(dialog).getByLabelText('Ejercicio') as HTMLSelectElement
    expect(Array.from(year.options).map((o) => o.value)).toEqual(['2027', '2028'])
    await waitFor(() => expect(within(dialog).getByRole('option', { name: '3205 · Utilidad acumulada' })).toBeInTheDocument())
    expect(within(dialog).queryByRole('option', { name: '4105 · Ventas' })).not.toBeInTheDocument()
    expect(within(dialog).queryByRole('option', { name: '3 · Capital contable' })).not.toBeInTheDocument()
    expect(within(dialog).queryByRole('option', { name: 'MAN · Manual' })).not.toBeInTheDocument()

    fireEvent.click(within(dialog).getByRole('button', { name: 'Cerrar ejercicio' }))

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    const post = fetchMock.mock.calls.find((c) => String(c[0]).endsWith('/fiscal-year-closings') && (c[1] as RequestInit | undefined)?.method === 'POST')!
    expect(JSON.parse((post[1] as RequestInit).body as string)).toEqual({
      year: 2027,
      retainedEarningsAccountPublicId: 'a-3205',
      voucherTypePublicId: 'vt-dia',
    })
    await waitFor(() => expect(screen.getByText('Ejercicio 2027')).toBeInTheDocument())
  })

  it('un error del backend se muestra en el diálogo', async () => {
    mockApi([
      {
        match: (u) => u.endsWith('/fiscal-year-closings'),
        status: 409,
        body: { title: 'Períodos abiertos en el ejercicio', detail: 'Cierra primero estos períodos: Octubre 2027.' },
      },
      ...routes(),
    ])
    renderAppAt('/periodos')

    fireEvent.click(await screen.findByRole('button', { name: 'Cerrar ejercicio' }))
    const dialog = screen.getByRole('dialog')
    await waitFor(() => expect(within(dialog).getByRole('option', { name: '3205 · Utilidad acumulada' })).toBeInTheDocument())
    fireEvent.click(within(dialog).getByRole('button', { name: 'Cerrar ejercicio' }))

    await waitFor(() => expect(screen.getByRole('dialog')).toHaveTextContent('Cierra primero estos períodos: Octubre 2027.'))
  })

  it('un Contador no ve la acción de cierre de ejercicio', async () => {
    mockApi(routes([closing2026]))
    renderAppAt('/periodos', 1)

    await waitFor(() => expect(screen.getByText('Ejercicio 2026')).toBeInTheDocument())
    expect(screen.queryByRole('button', { name: 'Cerrar ejercicio' })).not.toBeInTheDocument()
  })
})
