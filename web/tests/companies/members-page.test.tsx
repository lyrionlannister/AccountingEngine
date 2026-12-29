import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { mockApi, postedBody, renderAppAt } from '../helpers/render-app'

const me = { userId: 1, email: 'ana@acme.test', memberships: [{ companyPublicId: 'c-acme', companyName: 'Acme SA de CV', role: 0 }], expiresAt: '2100-01-01T00:00:00Z' }
const member = (id: string, email: string, role: string) => ({ membershipPublicId: id, userPublicId: `u-${id}`, email, role, grantedAt: '2026-01-05T12:00:00Z' })
const members = [member('m1', 'ana@acme.test', 'Admin'), member('m2', 'beto@acme.test', 'Accountant')]
const calls = (fetchMock: ReturnType<typeof vi.fn>, method: string) =>
  fetchMock.mock.calls.filter((c) => (c[1] as RequestInit | undefined)?.method === method).map((c) => [String(c[0]), (c[1] as RequestInit).body])

describe('Miembros', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('lista con el rol en español y no ofrece quitarse a uno mismo', async () => {
    mockApi([
      { match: (u) => u.endsWith('/auth/me'), body: me },
      { match: (u) => u.endsWith('/memberships'), body: members },
    ])
    renderAppAt('/miembros')
    expect(await screen.findByText('ana@acme.test (tú)')).toBeInTheDocument()
    expect(within(screen.getByRole('table')).getByText('Contador')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Quitar acceso a ana@acme.test' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Quitar acceso a beto@acme.test' })).toBeInTheDocument()
  })

  it('agrega, cambia el rol y quita el acceso con confirmación', async () => {
    const fetchMock = mockApi([
      { match: (u) => u.endsWith('/auth/me'), body: me },
      { match: (u, m) => u.endsWith('/memberships') && m === 'POST', status: 201, body: member('m3', 'caro@acme.test', 'Viewer') },
      { match: (u, m) => u.endsWith('/memberships') && m === 'GET', body: members },
      { match: (_, m) => m === 'PATCH' || m === 'DELETE', body: null },
    ])
    renderAppAt('/miembros')

    fireEvent.click(await screen.findByRole('button', { name: 'Agregar miembro' }))
    fireEvent.change(screen.getByLabelText('Correo'), { target: { value: 'caro@acme.test' } })
    fireEvent.change(screen.getByLabelText('Rol'), { target: { value: 'Viewer' } })
    fireEvent.click(screen.getByRole('button', { name: 'Agregar' }))
    expect(await screen.findByText('caro@acme.test ya tiene acceso.')).toBeInTheDocument()
    expect(postedBody(fetchMock, '/memberships')).toEqual({ email: 'caro@acme.test', role: 'Viewer' })

    fireEvent.click(await screen.findByRole('button', { name: 'Cambiar rol de beto@acme.test' }))
    fireEvent.change(screen.getByLabelText('Rol'), { target: { value: 'Admin' } })
    fireEvent.click(screen.getByRole('button', { name: 'Guardar rol' }))
    expect(await screen.findByText('Se cambió el rol de beto@acme.test.')).toBeInTheDocument()
    expect(calls(fetchMock, 'PATCH')).toEqual([['/api/companies/c-acme/memberships/m2/role', JSON.stringify({ role: 'Admin' })]])

    fireEvent.click(await screen.findByRole('button', { name: 'Quitar acceso a beto@acme.test' }))
    expect(calls(fetchMock, 'DELETE')).toEqual([])
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Quitar acceso' }))
    expect(await screen.findByText('beto@acme.test ya no tiene acceso.')).toBeInTheDocument()
    expect(calls(fetchMock, 'DELETE').map((c) => c[0])).toEqual(['/api/companies/c-acme/memberships/m2'])
  })

  it('un contador no ve la opción ni consulta la lista', async () => {
    const fetchMock = mockApi([])
    renderAppAt('/miembros', 1)
    expect(screen.getByText(/Solo un administrador de la empresa/)).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Empresas y usuarios' })).not.toBeInTheDocument()
    expect(fetchMock.mock.calls.some((c) => String(c[0]).endsWith('/memberships'))).toBe(false)
  })
})

describe('Nueva empresa', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  const open = () => {
    renderAppAt('/cuenta')
    fireEvent.click(screen.getByRole('button', { name: 'Menú de usuario' }))
    fireEvent.click(screen.getByRole('menuitem', { name: 'Nueva empresa' }))
    fireEvent.change(screen.getByLabelText('Nombre'), { target: { value: 'Filial' } })
    fireEvent.click(screen.getByRole('button', { name: 'Crear empresa' }))
  }
  const created = { match: (u: string, m: string) => u.endsWith('/api/companies') && m === 'POST', status: 201, body: { publicId: 'c-2', name: 'Filial', countryCode: 'CO', isActive: true } }

  it('la crea en el mismo grupo y entra a ella', async () => {
    const both = { ...me, memberships: [...me.memberships, { companyPublicId: 'c-2', companyName: 'Filial', role: 0 }] }
    const fetchMock = mockApi([created, { match: (u) => u.endsWith('/auth/me'), body: both }])
    open()
    await waitFor(() => expect(screen.getByRole('heading', { name: 'Panel del día' })).toBeInTheDocument())
    expect(JSON.parse(sessionStorage.getItem('ae_session')!).activeCompanyPublicId).toBe('c-2')
    expect(postedBody(fetchMock, '/api/companies')).toEqual({ name: 'Filial', countryCode: 'CO', basedOnCompanyPublicId: 'c-acme' })
  })

  it('si se creó pero no se pudo abrir, no ofrece crearla otra vez', async () => {
    mockApi([created])
    open()
    expect(await screen.findByText(/No la crees de nuevo/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Crear empresa' })).not.toBeInTheDocument()
  })
})

describe('Datos de la empresa', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('un Admin renombra la empresa y el nombre nuevo queda en la sesión', async () => {
    let companyName = 'Acme SA de CV'
    const fetchMock = vi.fn().mockImplementation(async (url: string, init?: RequestInit) => {
      if (url.endsWith('/auth/me'))
        return new Response(JSON.stringify({ ...me, memberships: [{ companyPublicId: 'c-acme', companyName, role: 0 }] }), { status: 200 })
      if (url.endsWith('/companies/c-acme') && init?.method === 'PUT') {
        companyName = JSON.parse(init.body as string).name
        return new Response(JSON.stringify({ publicId: 'c-acme', name: companyName, countryCode: 'MX', baseCurrencyCode: 'MXN', isActive: true }), { status: 200 })
      }
      if (url.endsWith('/companies/c-acme'))
        return new Response(JSON.stringify({ publicId: 'c-acme', name: companyName, countryCode: 'MX', baseCurrencyCode: 'MXN', isActive: true }), { status: 200 })
      if (url.endsWith('/memberships')) return new Response(JSON.stringify(members), { status: 200 })
      return new Response(JSON.stringify({ title: 'No encontrado' }), { status: 404 })
    })
    vi.stubGlobal('fetch', fetchMock)
    renderAppAt('/miembros')

    const input = await screen.findByLabelText('Nombre de la empresa')
    await waitFor(() => expect(input).toHaveValue('Acme SA de CV'))
    fireEvent.change(input, { target: { value: 'Acme Colombia S.A.S.' } })
    fireEvent.click(screen.getByRole('button', { name: 'Guardar nombre' }))

    await waitFor(() => expect(screen.getByText('Nombre de la empresa guardado.')).toBeInTheDocument())
    const put = fetchMock.mock.calls.find((c) => (c[1] as RequestInit | undefined)?.method === 'PUT')
    expect(JSON.parse((put![1] as RequestInit).body as string)).toEqual({ name: 'Acme Colombia S.A.S.' })
  })
})
