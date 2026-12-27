import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { pendingReopenRequests } from '../../src/accounting/utils/pending-reopen-requests'
import { readTokenClaims } from '../../src/auth/utils/token-claims'
import { calledUrls, mockApi, paged, postedBody, renderAppAt } from '../helpers/render-app'

const enero = { publicId: 'p-ene', name: 'Enero 2027', startDate: '2027-01-01', endDate: '2027-01-31', status: 'Closed', closedAt: '2027-02-02T15:00:00Z', closedBy: '7' }
const dic = { publicId: 'p-dic', name: 'Diciembre 2026', startDate: '2026-12-01', endDate: '2026-12-31', status: 'Closed', closedAt: '2027-01-02T15:00:00Z', closedBy: '7' }
const febrero = { publicId: 'p-feb', name: 'Febrero 2027', startDate: '2027-02-01', endDate: '2027-02-28', status: 'Open', closedAt: null, closedBy: null }

const event = (operation: string, actor: string, extra: Record<string, unknown> = {}) => ({
  publicId: `ev-${Math.random()}`, operation, actor, occurredAt: '2027-02-05T16:30:00Z', notes: null, journalEntryPublicId: null,
  accountingPeriodPublicId: null, periodReopenRequestPublicId: null, accountPublicId: null, costCenterPublicId: null, partyPublicId: null,
  voucherTypePublicId: null, fiscalYearClosingPublicId: null, ...extra,
})

/** JWT de prueba (sin firma válida: la web solo lee el payload). */
const tokenFor = (sub: string) => `x.${btoa(JSON.stringify({ sub, exp: 4102444800 })).replace(/=+$/, '')}.y`

const renderAs = (path: string, sub: string, role = 0) => renderAppAt(path, role, tokenFor(sub))

describe('Reapertura de períodos', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('pendientes = solicitadas sin resolver', () => {
    const events = [
      event('PeriodReopenRequested', '7', { periodReopenRequestPublicId: 'rr-1' }),
      event('PeriodReopenRequested', '8', { periodReopenRequestPublicId: 'rr-2' }),
      event('PeriodReopenResolved', '9', { periodReopenRequestPublicId: 'rr-1' }),
    ]
    expect(pendingReopenRequests(events as never).map((r) => r.publicId)).toEqual(['rr-2'])
  })

  it('lee sub y exp del token; un token ilegible no rompe', () => {
    expect(readTokenClaims(tokenFor('42'))).toEqual({ sub: '42', exp: 4102444800 })
    expect(readTokenClaims('basura')).toEqual({ sub: null, exp: null })
  })

  it('un Contador solicita la reapertura de un período cerrado con su motivo; un ejercicio cerrado no la ofrece', async () => {
    const fetchMock = mockApi([
      { match: (u) => u.includes('/accounting-periods') && !u.includes('reopen'), body: paged([dic, enero, febrero]) },
      { match: (u) => u.includes('/fiscal-year-closings'), body: [{ publicId: 'fy-26', year: 2026, retainedEarningsAccountPublicId: 'a', retainedEarningsAccountCode: '3101', accountingPeriodPublicId: 'p-dic', closedAt: '2027-01-02T15:00:00Z', closedBy: '7', journalEntryPublicIds: [] }] },
      { match: (u) => u.includes('/audit-trail'), body: paged([]) },
      { match: (u, m) => u.endsWith('/p-ene/reopen-requests') && m === 'POST', status: 201, body: { publicId: 'rr-1', status: 'Pending' } },
    ])
    renderAppAt('/periodos', 1)

    fireEvent.click(await screen.findByRole('button', { name: 'Solicitar reapertura de Enero 2027' }))
    expect(screen.queryByRole('button', { name: 'Solicitar reapertura de Diciembre 2026' })).not.toBeInTheDocument()
    expect(screen.getByText('Ejercicio cerrado')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Cerrar Febrero/ })).not.toBeInTheDocument()

    const dialog = screen.getByRole('dialog')
    expect(within(dialog).getByRole('button', { name: 'Enviar solicitud' })).toBeDisabled()
    fireEvent.change(within(dialog).getByLabelText('Motivo'), { target: { value: 'Falta provisión de nómina' } })
    fireEvent.click(within(dialog).getByRole('button', { name: 'Enviar solicitud' }))

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(postedBody(fetchMock, '/p-ene/reopen-requests')).toEqual({ reason: 'Falta provisión de nómina' })
  })

  it('otro administrador aprueba la solicitud pendiente; quien la pidió no puede resolverla', async () => {
    const fetchMock = mockApi([
      { match: (u) => u.includes('/accounting-periods'), body: paged([enero, febrero]) },
      { match: (u) => u.includes('/fiscal-year-closings'), body: [] },
      { match: (u) => u.includes('operation=PeriodReopenRequested'), body: paged([event('PeriodReopenRequested', '7', { periodReopenRequestPublicId: 'rr-1' }), event('PeriodReopenRequested', '9', { periodReopenRequestPublicId: 'rr-2' })]) },
      { match: (u) => u.includes('operation=PeriodReopenResolved'), body: paged([]) },
      { match: (u, m) => u.endsWith('/period-reopen-requests/rr-1/resolution') && m === 'POST', body: { publicId: 'rr-1', status: 'Approved' } },
    ])
    renderAs('/periodos', '9')

    await screen.findByText(/^Pedida por Usuario 7/)
    expect(screen.getByText(/^Pedida por Tú/)).toBeInTheDocument()
    expect(screen.getByText('Tu solicitud: la resuelve otro administrador.')).toBeInTheDocument()
    expect(screen.getAllByRole('button', { name: 'Aprobar' })).toHaveLength(1)

    fireEvent.click(screen.getByRole('button', { name: 'Aprobar' }))
    const dialog = screen.getByRole('dialog')
    expect(dialog).toHaveTextContent('no informa a qué período')
    fireEvent.change(within(dialog).getByLabelText(/Nota de la resolución/), { target: { value: 'Autorizado por dirección' } })
    fireEvent.click(within(dialog).getByRole('button', { name: 'Aprobar y reabrir' }))

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(postedBody(fetchMock, '/period-reopen-requests/rr-1/resolution')).toEqual({ approve: true, notes: 'Autorizado por dirección' })
  })
})

describe('Auditoría', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('lista eventos con operación, usuario y sobre qué, y filtra por operación y fechas', async () => {
    const fetchMock = mockApi([
      { match: (u) => u.endsWith('/api/companies/c-acme'), body: { publicId: 'c-acme', name: 'Acme', countryCode: 'MX', isActive: true } },
      { match: (u) => u.includes('/accounting-periods'), body: paged([febrero]) },
      { match: (u) => u.includes('/accounts?'), body: paged([{ publicId: 'a-1', code: '1101', name: 'Caja', nature: 'Debit', type: 'Asset', parentPublicId: null, allowsPosting: true, requiresCostCenter: false, requiresParty: false, isActive: true }]) },
      { match: (u) => u.includes('/cost-centers') || u.includes('/parties') || u.includes('/voucher-types'), body: paged([]) },
      {
        match: (u) => u.includes('/audit-trail'),
        body: paged([
          event('AccountCreated', '9', { accountPublicId: 'a-1' }),
          event('JournalEntryPosted', '7', { journalEntryPublicId: 'je-1' }),
          event('PeriodClosed', '7', { accountingPeriodPublicId: 'p-feb', notes: 'Cierre mensual' }),
        ]),
      },
    ])
    renderAs('/auditoria', '9')

    const table = await screen.findByRole('table')
    await waitFor(() => expect(within(table).getByText('1101 · Caja')).toBeInTheDocument())
    expect(within(table).getByText('Cuenta creada')).toBeInTheDocument()
    expect(within(table).getByText('Tú')).toBeInTheDocument()
    expect(within(table).getByRole('link', { name: 'Ver póliza' })).toHaveAttribute('href', '/polizas/je-1')
    expect(within(table).getByText('Febrero 2027')).toBeInTheDocument()
    expect(within(table).getByText('Cierre mensual')).toBeInTheDocument()

    fireEvent.change(screen.getByLabelText('Operación'), { target: { value: 'PeriodClosed' } })
    fireEvent.change(screen.getByLabelText('Desde'), { target: { value: '2027-02-01' } })
    await waitFor(() => expect(calledUrls(fetchMock)).toContain('/api/companies/c-acme/audit-trail?page=1&pageSize=50&operation=PeriodClosed&from=2027-02-01'))

    fireEvent.change(screen.getByLabelText('Hasta'), { target: { value: '2027-01-01' } })
    expect(screen.getByText('"Hasta" es anterior a "Desde".')).toBeInTheDocument()
  })
})
