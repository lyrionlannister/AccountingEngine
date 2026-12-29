import { fireEvent, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { calledUrls, mockApi, paged, renderAppAt } from '../helpers/render-app'

const co = { publicId: 'c-acme', name: 'Acme SAS', countryCode: 'CO', isActive: true }
const febrero = {
  publicId: 'p-feb', name: 'Febrero 2027', startDate: '2027-02-01', endDate: '2027-02-28',
  status: 'Open', closedAt: null, closedBy: null,
}
const dashboard = {
  date: '2027-02-15', currencyCode: 'COP', currentPeriod: null,
  balances: {
    cashAndBanks: 0, accountsReceivable: 0, accountsPayable: 0,
    revenueThisMonth: 0, expensesThisMonth: 0, resultThisMonth: 0,
  },
  tasks: [], upcomingReminders: [], notices: [], unreadNotifications: 0, monthlyFlow: [],
}

const searchResult = {
  query: 'proveedores',
  limit: 5,
  journalEntries: [
    {
      publicId: 'e-1', voucherTypeCode: 'CC', sequenceNumber: 42, entryDate: '2027-02-10',
      status: 'Posted', description: 'Pago a proveedores', sourceReference: 'FAC-9', link: '/polizas/e-1',
    },
  ],
  accounts: [
    {
      publicId: 'a-1', code: '220505', name: 'Proveedores nacionales', type: 'Liability',
      allowsPosting: true, isActive: true, link: '/libro-mayor?account=a-1',
    },
  ],
  parties: [
    {
      publicId: 't-1', code: '900123456', name: 'Distribuidora Andina SAS', isActive: true,
      link: '/maestros?tab=parties&q=900123456',
    },
  ],
  invoices: [
    {
      publicId: 'f-1', officialNumber: 'FE-1042', series: 'FE', consecutive: 1042, type: 'Invoice',
      status: 'Accepted', receiverName: 'Distribuidora Andina SAS', receiverTaxId: '900123456-1',
      issuedAt: '2027-02-11T15:00:00Z', link: '/facturacion/f-1',
    },
  ],
}

const entryDetail = {
  publicId: 'e-1', voucherTypePublicId: 'v-1', voucherTypeCode: 'CC',
  accountingPeriodPublicId: 'p-feb', accountingPeriodName: 'Febrero 2027',
  entryDate: '2027-02-10', sequenceNumber: 42, status: 'Posted',
  description: 'Pago a proveedores', sourceModule: null, sourceReference: 'FAC-9',
  reversalOfEntryPublicId: null, postedAt: '2027-02-10T15:00:00Z', postedBy: '1', lines: [],
}

const routes = (searchBody: unknown = searchResult, searchStatus = 200) => [
  { match: (u: string) => u.endsWith('/api/companies/c-acme'), body: co },
  { match: (u: string) => u.includes('/accounting-periods'), body: paged([febrero]) },
  { match: (u: string) => u.includes('/dashboard/today'), body: dashboard },
  { match: (u: string) => u.includes('/search?'), body: searchBody, status: searchStatus },
  { match: (u: string) => u.includes('/journal-entries/e-1'), body: entryDetail },
  { match: (u: string) => u.includes('/voucher-types'), body: paged([]) },
  { match: (u: string) => u.includes('/audit-trail'), body: paged([]) },
  { match: (u: string) => u.includes('/parties'), body: paged([]) },
]

const openWithShortcut = async () => {
  await screen.findByRole('heading', { name: 'Panel del día' })
  fireEvent.keyDown(document, { key: 'k', ctrlKey: true })
  return screen.findByRole('combobox', { name: /Buscar comprobantes/ })
}

describe('Buscador global Ctrl+K', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('abre con Ctrl+K, busca con debounce y agrupa comprobantes, PUC, terceros y facturas', async () => {
    const fetchMock = mockApi(routes())
    renderAppAt('/panel')

    const input = await openWithShortcut()
    expect(document.activeElement).toBe(input)
    expect(screen.getByRole('dialog', { name: 'Buscar en la empresa' })).toBeInTheDocument()

    fireEvent.change(input, { target: { value: 'proveedores' } })
    // Debounce: al teclear todavía no sale la petición.
    expect(calledUrls(fetchMock).some((u) => u.includes('/search?'))).toBe(false)

    expect(await screen.findByRole('group', { name: 'Comprobantes' })).toBeInTheDocument()
    expect(screen.getByRole('group', { name: 'Plan Único de Cuentas (PUC)' })).toBeInTheDocument()
    expect(screen.getByRole('group', { name: 'Terceros' })).toBeInTheDocument()
    expect(screen.getByRole('group', { name: 'Facturas' })).toBeInTheDocument()
    expect(screen.getByRole('option', { name: /CC 42 · Pago a proveedores/ })).toBeInTheDocument()
    expect(screen.getByRole('option', { name: /220505 · Proveedores nacionales/ })).toBeInTheDocument()
    expect(screen.getByRole('option', { name: /FE-1042 · Distribuidora Andina SAS/ })).toBeInTheDocument()

    const searchUrls = calledUrls(fetchMock).filter((u) => u.includes('/search?'))
    expect(searchUrls).toHaveLength(1)
    expect(searchUrls[0]).toContain('/api/companies/c-acme/search?q=proveedores&limit=5')
  })

  it('recorre con flechas entre grupos y Enter abre el resultado activo', async () => {
    mockApi(routes())
    renderAppAt('/panel')

    const input = await openWithShortcut()
    fireEvent.change(input, { target: { value: 'proveedores' } })
    const first = await screen.findByRole('option', { name: /CC 42/ })
    expect(first).toHaveAttribute('aria-selected', 'true')
    expect(input.getAttribute('aria-activedescendant')).toBe(first.id)

    fireEvent.keyDown(input, { key: 'ArrowDown' })
    const account = screen.getByRole('option', { name: /220505/ })
    expect(account).toHaveAttribute('aria-selected', 'true')
    expect(input.getAttribute('aria-activedescendant')).toBe(account.id)

    fireEvent.keyDown(input, { key: 'ArrowUp' })
    expect(first).toHaveAttribute('aria-selected', 'true')

    fireEvent.keyDown(input, { key: 'Enter' })
    expect(await screen.findByRole('heading', { name: 'Comprobante CC 42' })).toBeInTheDocument()
    expect(screen.queryByRole('dialog', { name: 'Buscar en la empresa' })).not.toBeInTheDocument()
  })

  it('Escape cierra y devuelve el foco al botón de búsqueda; el botón también abre', async () => {
    mockApi(routes())
    renderAppAt('/panel')
    await screen.findByRole('heading', { name: 'Panel del día' })

    const trigger = screen.getByRole('button', { name: 'Buscar en la empresa (Ctrl+K)' })
    trigger.focus()
    fireEvent.click(trigger)
    const input = await screen.findByRole('combobox', { name: /Buscar comprobantes/ })
    expect(document.activeElement).toBe(input)

    fireEvent.keyDown(document, { key: 'Escape' })
    await waitFor(() =>
      expect(screen.queryByRole('dialog', { name: 'Buscar en la empresa' })).not.toBeInTheDocument(),
    )
    expect(document.activeElement).toBe(trigger)
  })

  it('con un carácter no busca y sin coincidencias lo dice', async () => {
    const fetchMock = mockApi(routes({ ...searchResult, query: 'zz', journalEntries: [], accounts: [], parties: [], invoices: [] }))
    renderAppAt('/panel')

    const input = await openWithShortcut()
    fireEvent.change(input, { target: { value: 'z' } })
    expect(await screen.findByText('Escribe al menos 2 caracteres para buscar.')).toBeInTheDocument()
    expect(calledUrls(fetchMock).some((u) => u.includes('/search?'))).toBe(false)

    fireEvent.change(input, { target: { value: 'zz' } })
    expect((await screen.findAllByText(/Sin resultados para «zz»/)).length).toBeGreaterThan(0)
  })

  it('si el API falla muestra el error con reintento', async () => {
    mockApi(routes({ title: 'El servidor respondió de forma inesperada.' }, 500))
    renderAppAt('/panel')

    const input = await openWithShortcut()
    fireEvent.change(input, { target: { value: 'proveedores' } })

    expect(await screen.findByRole('alert')).toHaveTextContent('inesperada')
    expect(screen.getByRole('button', { name: 'Reintentar' })).toBeInTheDocument()
  })
})
