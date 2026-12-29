import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { mockApi, paged, renderAppAt } from '../helpers/render-app'

const enero = { publicId: 'p-ene', name: 'Enero 2027', startDate: '2027-01-01', endDate: '2027-01-31', status: 'Closed', closedAt: '2027-02-02T15:00:00Z', closedBy: '7' }
const febrero = { publicId: 'p-feb', name: 'Febrero 2027', startDate: '2027-02-01', endDate: '2027-02-28', status: 'Open', closedAt: null, closedBy: null }
const marzo = { publicId: 'p-mar', name: 'Marzo 2027', startDate: '2027-03-01', endDate: '2027-03-31', status: 'Open', closedAt: null, closedBy: null }

const checklistOk = {
  periodPublicId: 'p-mar', periodName: 'Marzo 2027', periodStatus: 'Open', canClose: true,
  items: [
    { key: 'periodOpen', status: 'Ok', count: 0, detail: null },
    { key: 'earlierPeriodsClosed', status: 'Ok', count: 0, detail: null },
    { key: 'noDraftEntries', status: 'Ok', count: 0, detail: null },
    { key: 'noDraftInvoices', status: 'Warning', count: 1, detail: 'Facturas en borrador con fecha en el período.' },
  ],
}

describe('Períodos', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('lista los períodos con su estado', async () => {
    mockApi([{ match: (u) => u.includes('/accounting-periods'), body: paged([enero, febrero]) }])

    renderAppAt('/periodos')

    const table = await screen.findByRole('table')
    await waitFor(() => expect(within(table).getByText('Enero 2027')).toBeInTheDocument())
    expect(within(table).getByText('Cerrado')).toBeInTheDocument()
    expect(within(table).getByText('Abierto')).toBeInTheDocument()
  })

  it('el header muestra el período abierto más reciente y permite cambiarlo', async () => {
    mockApi([{ match: (u) => u.includes('/accounting-periods'), body: paged([enero, febrero, marzo]) }])

    renderAppAt('/panel')

    const selector = (await screen.findByLabelText('Período en curso')) as HTMLSelectElement
    await waitFor(() => expect(selector.value).toBe('p-mar'))
    expect(screen.queryByText('Octubre 2026')).not.toBeInTheDocument()

    fireEvent.change(selector, { target: { value: 'p-ene' } })

    expect(selector.value).toBe('p-ene')
    expect(screen.getByText('Período cerrado')).toBeInTheDocument()
  })

  it('sin períodos el header y la página dicen "Sin períodos", no un error', async () => {
    mockApi([{ match: (u) => u.includes('/accounting-periods'), body: paged([]) }])

    renderAppAt('/periodos')

    await waitFor(() => expect(screen.getAllByText('Sin períodos').length).toBeGreaterThanOrEqual(2))
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })
})

describe('Cierre de período', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('un Admin cierra un período con confirmación y la lista y el header se actualizan', async () => {
    let closed = false
    const fetchMock = vi.fn().mockImplementation(async (url: string, init: RequestInit) => {
      if (url.endsWith('/accounting-periods/p-mar/close-checklist')) {
        return new Response(JSON.stringify(checklistOk), { status: 200 })
      }
      if (url.endsWith('/accounting-periods/p-mar/closure') && init.method === 'POST') {
        closed = true
        return new Response(JSON.stringify({ publicId: 'p-mar', status: 'Closed' }), { status: 200 })
      }
      if (url.includes('/accounting-periods')) {
        const items = closed ? [enero, febrero, { ...marzo, status: 'Closed', closedAt: '2027-04-01T00:00:00Z' }] : [enero, febrero, marzo]
        return new Response(JSON.stringify(paged(items)), { status: 200 })
      }
      return new Response(JSON.stringify({ title: 'No encontrado' }), { status: 404 })
    })
    vi.stubGlobal('fetch', fetchMock)
    renderAppAt('/periodos')

    fireEvent.click(await screen.findByRole('button', { name: 'Cerrar Marzo 2027' }))
    const dialog = screen.getByRole('dialog')
    expect(dialog).toHaveTextContent('solicitud de reapertura aprobada')
    // El checklist guiado se muestra y el aviso de factura en borrador no traba el cierre.
    await waitFor(() => expect(dialog).toHaveTextContent('Sin comprobantes en borrador'))
    expect(dialog).toHaveTextContent('Sin facturas en borrador del período (1)')
    fireEvent.click(within(dialog).getByRole('button', { name: 'Cerrar período' }))

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Cerrar Marzo 2027' })).not.toBeInTheDocument())
    // El header pasa al abierto más reciente que queda.
    expect((screen.getByLabelText('Período en curso') as HTMLSelectElement).value).toBe('p-feb')
  })

  it('un error del backend se muestra en el diálogo', async () => {
    mockApi([
      { match: (u) => u.endsWith('/close-checklist'), body: checklistOk },
      { match: (u) => u.endsWith('/closure'), status: 409, body: { title: 'El período tiene asientos en borrador', detail: 'El período contable tiene asientos sin contabilizar o descartar; resuélvelos antes de cerrarlo.' } },
      { match: (u) => u.includes('/accounting-periods'), body: paged([marzo]) },
    ])
    renderAppAt('/periodos')

    fireEvent.click(await screen.findByRole('button', { name: 'Cerrar Marzo 2027' }))
    const dialog = screen.getByRole('dialog')
    await waitFor(() => expect(within(dialog).getByRole('button', { name: 'Cerrar período' })).toBeEnabled())
    fireEvent.click(within(dialog).getByRole('button', { name: 'Cerrar período' }))

    await waitFor(() => expect(screen.getByRole('dialog')).toHaveTextContent('resuélvelos antes de cerrarlo'))
  })

  it('un Contador no ve la acción de cierre', async () => {
    mockApi([{ match: (u) => u.includes('/accounting-periods'), body: paged([marzo]) }])

    renderAppAt('/periodos', 1)

    await screen.findByRole('table')
    await waitFor(() => expect(within(screen.getByRole('table')).getByText('Marzo 2027')).toBeInTheDocument())
    expect(screen.queryByRole('button', { name: 'Cerrar Marzo 2027' })).not.toBeInTheDocument()
  })

  it('con borradores el checklist bloquea el cierre y dice qué resolver', async () => {
    mockApi([
      {
        match: (u) => u.endsWith('/close-checklist'),
        body: {
          ...checklistOk,
          canClose: false,
          items: [
            { key: 'periodOpen', status: 'Ok', count: 0, detail: null },
            { key: 'noDraftEntries', status: 'Blocking', count: 2, detail: 'Contabiliza o descarta los borradores del período antes de cerrarlo.' },
            { key: 'noRejectedInvoices', status: 'Warning', count: 1, detail: 'Facturas rechazadas con fecha en el período.' },
          ],
        },
      },
      { match: (u) => u.includes('/accounting-periods'), body: paged([marzo]) },
    ])
    renderAppAt('/periodos')

    fireEvent.click(await screen.findByRole('button', { name: 'Cerrar Marzo 2027' }))
    const dialog = screen.getByRole('dialog')
    await waitFor(() => expect(dialog).toHaveTextContent('Sin comprobantes en borrador (2)'))
    expect(dialog).toHaveTextContent('Sin facturas rechazadas del período (1)')
    expect(within(dialog).getByRole('button', { name: 'Cerrar período' })).toBeDisabled()
  })
})
