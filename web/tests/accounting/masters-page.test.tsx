import { fireEvent, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { calledUrls, mockApi, paged, renderAppAt } from '../helpers/render-app'

describe('Maestros', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('muestra centros de costo y cambia de pestaña a terceros y tipos de comprobante', async () => {
    const fetchMock = mockApi([
      { match: (u) => u.includes('/cost-centers'), body: paged([{ publicId: 'cc-1', code: 'CC1', name: 'Ventas', isActive: true }]) },
      { match: (u) => u.includes('/parties'), body: paged([{ publicId: 'pa-1', code: '900123', name: 'Proveedor SA', isActive: false }]) },
      { match: (u) => u.includes('/voucher-types'), body: paged([{ publicId: 'vt-1', code: 'DIA', name: 'Diario', numberingMode: 'Automatic', isActive: true }]) },
      { match: (u) => u.includes('/accounting-periods'), body: paged([]) },
    ])

    renderAppAt('/maestros')

    await waitFor(() => expect(screen.getByText('Ventas')).toBeInTheDocument())

    fireEvent.click(screen.getByRole('tab', { name: 'Terceros' }))
    await waitFor(() => expect(screen.getByText('Proveedor SA')).toBeInTheDocument())
    expect(screen.getByText('Inactivo')).toBeInTheDocument()

    fireEvent.click(screen.getByRole('tab', { name: 'Tipos de comprobante' }))
    await waitFor(() => expect(screen.getByText('Diario')).toBeInTheDocument())
    expect(screen.getByText('Automática')).toBeInTheDocument()
    expect(calledUrls(fetchMock)).toContain('/api/companies/c-acme/voucher-types?page=1&pageSize=100')
  })
})
