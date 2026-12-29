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

describe('Editar y desactivar maestros', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('un Admin renombra un tercero sin tocar su código', async () => {
    let name = 'Proveedor SA'
    const fetchMock = vi.fn().mockImplementation(async (url: string, init?: RequestInit) => {
      if (url.endsWith('/parties/pa-1') && init?.method === 'PUT') {
        name = JSON.parse(init.body as string).name
        return new Response(JSON.stringify({ publicId: 'pa-1', code: '900123', name, isActive: true }), { status: 200 })
      }
      if (url.includes('/parties')) return new Response(JSON.stringify(paged([{ publicId: 'pa-1', code: '900123', name, isActive: true }])), { status: 200 })
      if (url.includes('/cost-centers')) return new Response(JSON.stringify(paged([])), { status: 200 })
      if (url.includes('/accounting-periods')) return new Response(JSON.stringify(paged([])), { status: 200 })
      return new Response(JSON.stringify({ title: 'No encontrado' }), { status: 404 })
    })
    vi.stubGlobal('fetch', fetchMock)
    renderAppAt('/maestros?tab=parties')

    fireEvent.click(await screen.findByRole('button', { name: 'Editar 900123' }))
    const dialog = screen.getByRole('dialog')
    expect(dialog).toHaveTextContent('El código no se puede cambiar')
    fireEvent.change(screen.getByLabelText('Nombre'), { target: { value: 'Proveedor S.A.S.' } })
    fireEvent.click(screen.getByRole('button', { name: 'Guardar cambios' }))

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    await waitFor(() => expect(screen.getByText('Proveedor S.A.S.')).toBeInTheDocument())
    const put = fetchMock.mock.calls.find((c) => String(c[0]).endsWith('/parties/pa-1'))
    expect(JSON.parse((put![1] as RequestInit).body as string)).toEqual({ name: 'Proveedor S.A.S.' })
  })

  it('desactivar con borradores vivos muestra el rechazo del API', async () => {
    mockApi([
      {
        match: (u, m) => u.endsWith('/cost-centers/cc-1/deactivation') && m === 'POST',
        status: 409,
        body: { title: 'Registro en uso', detail: 'El centro de costo «CC1» está en 2 línea(s) de borradores sin contabilizar.' },
      },
      { match: (u) => u.includes('/cost-centers'), body: paged([{ publicId: 'cc-1', code: 'CC1', name: 'Ventas', isActive: true }]) },
      { match: (u) => u.includes('/accounting-periods'), body: paged([]) },
    ])
    renderAppAt('/maestros')

    fireEvent.click(await screen.findByRole('button', { name: 'Desactivar CC1' }))
    fireEvent.click(screen.getByRole('button', { name: 'Desactivar' }))

    await waitFor(() => expect(screen.getByRole('dialog')).toHaveTextContent('borradores sin contabilizar'))
  })

  it('un Contador no ve acciones de edición', async () => {
    mockApi([
      { match: (u) => u.includes('/cost-centers'), body: paged([{ publicId: 'cc-1', code: 'CC1', name: 'Ventas', isActive: true }]) },
      { match: (u) => u.includes('/accounting-periods'), body: paged([]) },
    ])
    renderAppAt('/maestros', 1)

    await screen.findByText('Ventas')
    expect(screen.queryByRole('button', { name: 'Editar CC1' })).not.toBeInTheDocument()
  })
})
