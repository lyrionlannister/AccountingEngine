import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { mockApi, paged, renderAppAt } from '../helpers/render-app'

const enero = { publicId: 'p-ene', name: 'Enero 2027', startDate: '2027-01-01', endDate: '2027-01-31', status: 'Closed', closedAt: '2027-02-02T15:00:00Z', closedBy: '7' }
const febrero = { publicId: 'p-feb', name: 'Febrero 2027', startDate: '2027-02-01', endDate: '2027-02-28', status: 'Open', closedAt: null, closedBy: null }
const marzo = { publicId: 'p-mar', name: 'Marzo 2027', startDate: '2027-03-01', endDate: '2027-03-31', status: 'Open', closedAt: null, closedBy: null }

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
