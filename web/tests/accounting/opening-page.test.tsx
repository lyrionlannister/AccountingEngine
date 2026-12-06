import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { mockApi, paged, renderAppAt } from '../helpers/render-app'

const mx = { publicId: 'c-acme', name: 'Acme', countryCode: 'MX', isActive: true }
const enero = { publicId: 'p-ene', name: 'Enero 2027', startDate: '2027-01-01', endDate: '2027-01-31', status: 'Open', closedAt: null, closedBy: null }
const account = (publicId: string, code: string, name: string, type = 'Asset') => ({
  publicId, code, name, nature: 'Debit', type, parentPublicId: null, allowsPosting: true, requiresCostCenter: false, requiresParty: false, isActive: true,
})
const savedLine = (accountPublicId: string, accountCode: string, accountName: string, debitAmount: number, creditAmount: number) => ({
  accountingPeriodPublicId: 'p-ene', accountPublicId, accountCode, accountName, currencyCode: 'MXN', debitAmount, creditAmount,
})

const baseRoutes = [
  { match: (u: string) => u.endsWith('/api/companies/c-acme'), body: mx },
  { match: (u: string) => u.includes('/accounting-periods'), body: paged([enero]) },
  { match: (u: string) => u.includes('/accounts?'), body: paged([account('a-1105', '1105', 'Caja'), account('a-3105', '3105', 'Capital', 'Equity')]) },
  { match: (u: string) => u.includes('/api/currencies'), body: paged([{ code: 'MXN', name: 'Peso mexicano', decimalPlaces: 2, isActive: true }]) },
]

const setLine = (index: number, accountPublicId: string, debit: string, credit: string) => {
  fireEvent.change(screen.getByLabelText(`Cuenta de la línea ${index}`), { target: { value: accountPublicId } })
  fireEvent.change(screen.getByLabelText(`Debe de la línea ${index}`), { target: { value: debit } })
  fireEvent.change(screen.getByLabelText(`Haber de la línea ${index}`), { target: { value: credit } })
}

describe('Apertura', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('muestra la diferencia en vivo y solo permite guardar cuando cuadra', async () => {
    mockApi([...baseRoutes, { match: (u) => u.includes('/opening-balances'), body: paged([]) }])
    renderAppAt('/apertura')

    await waitFor(() => expect(screen.getAllByRole('option', { name: '1105 · Caja' }).length).toBeGreaterThan(0))
    const save = screen.getByRole('button', { name: 'Guardar apertura' })
    expect(save).toBeDisabled()

    setLine(1, 'a-1105', '1500', '')
    setLine(2, 'a-3105', '', '1000')
    expect(screen.getByText('Diferencia: 500.00')).toBeInTheDocument()
    expect(save).toBeDisabled()

    setLine(2, 'a-3105', '', '1500')
    expect(screen.getByText('Cuadrada')).toBeInTheDocument()
    expect(save).toBeEnabled()
  })

  it('envía todas las líneas de una vez y luego muestra la apertura guardada', async () => {
    let saved = false
    const fetchMock = vi.fn().mockImplementation(async (url: string, init?: RequestInit) => {
      if (url.endsWith('/opening-balances') && init?.method === 'POST') {
        saved = true
        return new Response(JSON.stringify([]), { status: 201 })
      }
      if (url.includes('/opening-balances')) {
        const items = saved ? [savedLine('a-1105', '1105', 'Caja', 1500, 0), savedLine('a-3105', '3105', 'Capital', 0, 1500)] : []
        return new Response(JSON.stringify(paged(items)), { status: 200 })
      }
      const route = baseRoutes.find((r) => r.match(url))
      return new Response(JSON.stringify(route?.body ?? { title: 'No encontrado' }), { status: route ? 200 : 404 })
    })
    vi.stubGlobal('fetch', fetchMock)
    renderAppAt('/apertura')

    await waitFor(() => expect(screen.getAllByRole('option', { name: '1105 · Caja' }).length).toBeGreaterThan(0))
    setLine(1, 'a-1105', '1,500.00', '')
    setLine(2, 'a-3105', '', '1500')
    fireEvent.click(screen.getByRole('button', { name: 'Guardar apertura' }))

    await waitFor(() => expect(screen.getByRole('table')).toBeInTheDocument())
    const post = fetchMock.mock.calls.find((c) => (c[1] as RequestInit | undefined)?.method === 'POST')!
    expect(JSON.parse((post[1] as RequestInit).body as string)).toEqual({
      accountingPeriodPublicId: 'p-ene',
      currencyCode: 'MXN',
      lines: [
        { accountPublicId: 'a-1105', debitAmount: 1500, creditAmount: 0 },
        { accountPublicId: 'a-3105', debitAmount: 0, creditAmount: 1500 },
      ],
    })
    expect(within(screen.getByRole('table')).getByText('Capital')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Guardar apertura' })).not.toBeInTheDocument()
  })

  it('un error del backend se muestra arriba del formulario', async () => {
    mockApi([
      { match: (u) => u.includes('/opening-balances?'), body: paged([]) },
      {
        match: (u) => u.endsWith('/opening-balances'),
        status: 409,
        body: { title: 'Apertura ya cargada', detail: 'La empresa ya tiene su apertura. Los saldos de los períodos siguientes se arrastran solos.' },
      },
      ...baseRoutes,
    ])
    renderAppAt('/apertura')

    await waitFor(() => expect(screen.getAllByRole('option', { name: '1105 · Caja' }).length).toBeGreaterThan(0))
    setLine(1, 'a-1105', '10', '')
    setLine(2, 'a-3105', '', '10')
    fireEvent.click(screen.getByRole('button', { name: 'Guardar apertura' }))

    await waitFor(() => expect(screen.getByText(/se arrastran solos/)).toBeInTheDocument())
  })

  it('un Contador solo consulta: no ve el formulario', async () => {
    mockApi([...baseRoutes, { match: (u) => u.includes('/opening-balances'), body: paged([]) }])
    renderAppAt('/apertura', 1)

    await waitFor(() => expect(screen.getByText('Solo un administrador puede cargar la apertura.')).toBeInTheDocument())
    expect(screen.queryByRole('button', { name: 'Guardar apertura' })).not.toBeInTheDocument()
  })
})
