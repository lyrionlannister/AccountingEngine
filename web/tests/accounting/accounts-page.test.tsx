import { fireEvent, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { calledUrls, mockApi, paged, renderAppAt } from '../helpers/render-app'

const caja = {
  publicId: 'a-1105', code: '1105', name: 'Caja', nature: 'Debit', type: 'Asset', parentPublicId: null,
  allowsPosting: true, requiresCostCenter: false, requiresParty: false, isActive: true,
}

describe('Catálogo de cuentas', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('lista las cuentas de la empresa activa', async () => {
    const fetchMock = mockApi([{ match: (u) => u.includes('/accounts'), body: paged([caja]) }])

    renderAppAt('/cuentas')

    await waitFor(() => expect(screen.getByText('Caja')).toBeInTheDocument())
    expect(screen.getByText('1105')).toBeInTheDocument()
    expect(screen.getByRole('cell', { name: 'Deudora' })).toBeInTheDocument()
    expect(screen.getByRole('cell', { name: 'Activo' })).toBeInTheDocument()
    expect(calledUrls(fetchMock)).toContain('/api/companies/c-acme/accounts?page=1&pageSize=50')
  })

  it('un filtro pide al API con ese filtro y vuelve a la página 1', async () => {
    const fetchMock = mockApi([{ match: (u) => u.includes('/accounts'), body: paged([caja]) }])
    renderAppAt('/cuentas?page=3')
    await waitFor(() => expect(calledUrls(fetchMock)).toContain('/api/companies/c-acme/accounts?page=3&pageSize=50'))

    fireEvent.change(screen.getByLabelText('Naturaleza'), { target: { value: 'Credit' } })

    await waitFor(() =>
      expect(calledUrls(fetchMock)).toContain('/api/companies/c-acme/accounts?page=1&pageSize=50&nature=Credit'),
    )
  })

  it('sin cuentas muestra un estado vacío, no una tabla muda', async () => {
    mockApi([{ match: (u) => u.includes('/accounts'), body: paged([]) }])

    renderAppAt('/cuentas')

    await waitFor(() => expect(screen.getByText('No hay cuentas con estos filtros.')).toBeInTheDocument())
  })

  it('un error del API se muestra con su mensaje', async () => {
    mockApi([{ match: (u) => u.includes('/accounts'), status: 500, body: { title: 'Error interno' } }])

    renderAppAt('/cuentas')

    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Error interno'))
  })
})
