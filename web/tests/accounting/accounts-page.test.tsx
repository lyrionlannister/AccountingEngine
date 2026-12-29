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
    expect(calledUrls(fetchMock)).toContain('/api/companies/c-acme/accounts?page=1&pageSize=100')
  })

  it('un filtro de naturaleza pide al API con ese filtro y vuelve a la página 1', async () => {
    const fetchMock = mockApi([{ match: (u) => u.includes('/accounts'), body: paged([caja]) }])
    renderAppAt('/cuentas?page=3')
    await screen.findByText('Caja')

    fireEvent.change(screen.getByLabelText('Naturaleza'), { target: { value: 'Credit' } })

    await waitFor(() => expect(calledUrls(fetchMock)).toContain('/api/companies/c-acme/accounts?nature=Credit&page=1&pageSize=100'))
  })

  it('busca por código o nombre sin acentos, pagina localmente y limpia los filtros', async () => {
    const many = Array.from({ length: 120 }, (_, i) => ({ ...caja, publicId: `a-${i}`, code: String(6000 + i), name: i === 110 ? 'Depósitos en garantía' : `Gasto ${i}` }))
    mockApi([
      { match: (u) => u.includes('/accounts') && u.includes('page=1&'), body: paged(many.slice(0, 100), 120, 1, 100) },
      { match: (u) => u.includes('/accounts') && u.includes('page=2&'), body: paged(many.slice(100), 120, 2, 100) },
    ])
    renderAppAt('/cuentas')

    await screen.findByText('Gasto 0')
    expect(screen.getByText('120 cuentas')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Página 3' })).toBeInTheDocument()

    fireEvent.change(screen.getByLabelText('Buscar'), { target: { value: 'depositos' } })
    await waitFor(() => expect(screen.getByText('Depósitos en garantía')).toBeInTheDocument())
    expect(screen.queryByText('Gasto 0')).not.toBeInTheDocument()
    expect(screen.getByText('1 cuenta')).toBeInTheDocument()

    fireEvent.change(screen.getByLabelText('Buscar'), { target: { value: 'zzz' } })
    expect(await screen.findByText('Ninguna cuenta coincide con "zzz".')).toBeInTheDocument()

    fireEvent.click(screen.getByRole('button', { name: 'Limpiar filtros' }))
    await screen.findByText('Gasto 0')
    expect(screen.getByLabelText('Buscar')).toHaveValue('')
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

describe('Editar y desactivar cuentas del PUC', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('un Admin desactiva una cuenta y la lista refleja el estado', async () => {
    let active = true
    const fetchMock = vi.fn().mockImplementation(async (url: string, init?: RequestInit) => {
      if (url.endsWith('/accounts/a-1105/deactivation') && init?.method === 'POST') {
        active = false
        return new Response(JSON.stringify({ ...caja, isActive: false }), { status: 200 })
      }
      if (url.includes('/accounts')) return new Response(JSON.stringify(paged([{ ...caja, isActive: active }])), { status: 200 })
      if (url.includes('/accounting-periods')) return new Response(JSON.stringify(paged([])), { status: 200 })
      return new Response(JSON.stringify({ title: 'No encontrado' }), { status: 404 })
    })
    vi.stubGlobal('fetch', fetchMock)
    renderAppAt('/cuentas')

    fireEvent.click(await screen.findByRole('button', { name: 'Desactivar cuenta 1105' }))
    fireEvent.click(screen.getByRole('button', { name: 'Desactivar' }))

    await waitFor(() => expect(screen.getByText('Inactiva')).toBeInTheDocument())
    expect(screen.getByRole('button', { name: 'Activar cuenta 1105' })).toBeInTheDocument()
  })
})
