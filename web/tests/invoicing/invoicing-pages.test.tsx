import { act, fireEvent, screen, waitFor, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { calledUrls, mockApi, paged, postedBody, renderAppAt } from '../helpers/render-app'

const company = (countryCode: string) => ({ match: (u: string) => u.endsWith('/api/companies/c-acme'), body: { publicId: 'c-acme', name: 'Acme', countryCode, isActive: true } })
const issuer = { taxId: '900123456', legalName: 'Acme SAS', numberingRangeId: 4, creditNoteRangeId: null, defaultTaxRate: 0.19, connectedAt: '2026-12-01T00:00:00Z' }
const issuerRoute = { match: (u: string, m: string) => u.endsWith('/invoicing/issuer') && m === 'GET', body: issuer }
const invoice = (changes: object = {}) => ({
  publicId: 'f1', countryCode: 'CO', currencyCode: 'COP', type: 'Invoice', status: 'Draft', receiverTaxId: '800999', receiverName: 'Cliente SA', issuedAt: '2026-12-27T15:00:00Z',
  subtotal: 100000, taxTotal: 19000, total: 119000, providerError: null, officialNumber: null, uniqueCode: null, awaitingProvider: false, cancellationPending: false, cancellationReason: null,
  receiver: { identificationType: '31', isLegalEntity: true, email: null, address: null, municipalityCode: null }, payment: { isCredit: false, methodCode: '10', dueDate: null },
  lines: [{ description: 'Asesoría', productCode: null, quantity: 1, unitPrice: 100000, taxRate: 0.19, taxCode: '01', subtotal: 100000, taxAmount: 19000 }],
  ...changes,
})
const reads = (body: object) => ({ match: (u: string, m: string) => u.endsWith('/documents/f1') && m === 'GET', body })
const type = (label: string | RegExp, value: string) => fireEvent.change(screen.getByLabelText(label), { target: { value } })

afterEach(() => {
  vi.useRealTimers()
  vi.unstubAllGlobals()
  sessionStorage.clear()
})

describe('Facturación', () => {
  it('en México avisa que no está disponible y no consulta nada', async () => {
    const fetchMock = mockApi([company('MX')])
    renderAppAt('/facturacion')
    expect(await screen.findByText(/todavía no está disponible para empresas de tu país/)).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Facturación' })).not.toBeInTheDocument()
    expect(calledUrls(fetchMock).some((u) => u.includes('/invoicing/'))).toBe(false)
  })

  it('sin emisor, el administrador lo conecta y las credenciales no quedan en pantalla', async () => {
    let connected = false
    const base = mockApi([company('CO'), { match: (u) => u.includes('/documents?'), body: paged([]) }])
    const fetchMock = vi.fn().mockImplementation(async (url: string, init?: RequestInit) => {
      if (!url.endsWith('/invoicing/issuer')) return base(url, init)
      if (init?.method === 'POST') connected = true
      return connected ? new Response(JSON.stringify(issuer), { status: 200 }) : new Response(JSON.stringify({ title: 'Sin emisor' }), { status: 404 })
    })
    vi.stubGlobal('fetch', fetchMock)
    renderAppAt('/facturacion')

    fireEvent.click(await screen.findByRole('button', { name: 'Conectar emisor' }))
    type('NIT', '900123456')
    type('Razón social', 'Acme SAS')
    type('Client ID', 'cid')
    type('Client secret', 'csecret')
    type('Usuario de Factus', 'user')
    type('Contraseña de Factus', 'pass')
    type(/Rango para facturas/, 'x4')
    expect(screen.getByRole('button', { name: 'Conectar' })).toBeDisabled()
    type(/Rango para facturas/, '4')
    fireEvent.click(screen.getByRole('button', { name: 'Conectar' }))

    expect(await screen.findByText('Emisor conectado. Ya puedes facturar.')).toBeInTheDocument()
    expect(await screen.findByRole('button', { name: 'Nueva factura' })).toBeInTheDocument()
    expect(postedBody(fetchMock, '/invoicing/issuer')).toEqual({
      taxId: '900123456', legalName: 'Acme SAS', numberingRangeId: 4, creditNoteRangeId: null, clientId: 'cid', clientSecret: 'csecret', username: 'user', password: 'pass', defaultTaxRate: 0.19,
    })
  })

  it('un usuario de consulta ve las facturas pero no puede crear ni conectar', async () => {
    mockApi([company('CO'), issuerRoute, { match: (u) => u.includes('/documents?'), body: paged([invoice({ status: 'Accepted', officialNumber: 'SETP1' })]) }])
    renderAppAt('/facturacion', 2)
    expect(await screen.findByRole('link', { name: 'SETP1' })).toHaveAttribute('href', '/facturacion/f1')
    expect(await screen.findByText('Acme SAS')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Nueva factura' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Cambiar emisor' })).not.toBeInTheDocument()
  })
})

describe('Nueva factura', () => {
  it('guarda el borrador, y reintentar lo mismo tras un fallo usa la misma clave', async () => {
    let attempts = 0
    const base = mockApi([company('CO'), issuerRoute, reads(invoice())])
    const fetchMock = vi.fn().mockImplementation(async (url: string, init?: RequestInit) => {
      if (!url.endsWith('/invoicing/documents')) return base(url, init)
      attempts += 1
      return attempts < 3 ? new Response(JSON.stringify({ title: 'Falló' }), { status: 500 }) : new Response(JSON.stringify(invoice()), { status: 201 })
    })
    vi.stubGlobal('fetch', fetchMock)
    renderAppAt('/facturacion/nueva')

    await screen.findByLabelText('Número de documento')
    type('Número de documento', '800999')
    type('Nombre o razón social', 'Cliente SA')
    type('Descripción', 'Asesoría')
    type('Precio sin IVA', '100.000,50')
    expect(screen.getByText('Total 119.000,60')).toBeInTheDocument()
    const save = screen.getByRole('button', { name: 'Guardar borrador' })
    fireEvent.click(save)
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Falló'))
    fireEvent.click(save)
    await waitFor(() => expect(attempts).toBe(2))
    await waitFor(() => expect(save).toBeEnabled())
    type('Descripción', 'Asesoría contable')
    fireEvent.click(save)
    await waitFor(() => expect(screen.getByRole('button', { name: 'Emitir' })).toBeInTheDocument())

    const bodies = fetchMock.mock.calls.filter((c) => String(c[0]).endsWith('/invoicing/documents')).map((c) => JSON.parse((c[1] as RequestInit).body as string))
    expect(bodies[0].idempotencyKey).toMatch(/^[0-9a-f]{32}$/)
    expect(bodies[1].idempotencyKey).toBe(bodies[0].idempotencyKey)
    expect(bodies[2].idempotencyKey).not.toBe(bodies[0].idempotencyKey)
    expect(bodies[0]).toMatchObject({
      type: 0, receiverTaxId: '800999', receiverName: 'Cliente SA', lines: [{ description: 'Asesoría', productCode: null, quantity: 1, unitPrice: 100000.5, taxRate: 0.19 }],
      receiver: { identificationType: '31', isLegalEntity: true, email: null }, payment: { isCredit: false, methodCode: '10', dueDate: null },
    })
  })
})

describe('Detalle de la factura', () => {
  it('emitir pide confirmación y sigue la validación hasta el resultado', async () => {
    const fetchMock = mockApi([
      company('CO'),
      reads(invoice()),
      { match: (u) => u.endsWith('/f1/emit'), body: invoice({ status: 'Sent', awaitingProvider: true }) },
      { match: (u) => u.endsWith('/f1/refresh'), body: invoice({ status: 'Accepted', officialNumber: 'SETP990', uniqueCode: 'cufe-abc' }) },
    ])
    renderAppAt('/facturacion/f1')
    fireEvent.click(await screen.findByRole('button', { name: 'Emitir' }))
    expect(calledUrls(fetchMock).some((u) => u.endsWith('/emit'))).toBe(false)

    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] })
    fireEvent.click(screen.getByRole('button', { name: 'Emitir ante la DIAN' }))
    expect(await screen.findByText('En validación')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /emisión/ })).not.toBeInTheDocument()
    await act(async () => {
      vi.advanceTimersByTime(10_000)
    })
    expect(await screen.findByRole('heading', { name: 'Factura SETP990' })).toBeInTheDocument()
    expect(screen.getByText('cufe-abc')).toBeInTheDocument()
  })

  it('una rechazada muestra el motivo y deja reintentar', async () => {
    mockApi([company('CO'), reads(invoice({ status: 'Rejected', providerError: 'NIT no válido' }))])
    renderAppAt('/facturacion/f1')
    expect(await screen.findByRole('alert')).toHaveTextContent('NIT no válido')
    expect(screen.getByRole('button', { name: 'Reintentar emisión' })).toBeInTheDocument()
  })

  it('una aceptada se descarga y se anula con motivo', async () => {
    const accepted = invoice({ status: 'Accepted', officialNumber: 'SETP990' })
    const fetchMock = mockApi([
      company('CO'),
      reads(accepted),
      { match: (u) => u.endsWith('/f1/pdf'), body: 'contenido' },
      { match: (u) => u.endsWith('/f1/cancel'), body: { ...accepted, cancellationPending: true, cancellationReason: 'Error en el valor' } },
    ])
    const createObjectURL = vi.fn(() => 'blob:x')
    vi.stubGlobal('URL', Object.assign(URL, { createObjectURL, revokeObjectURL: vi.fn() }))
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
    renderAppAt('/facturacion/f1')

    fireEvent.click(await screen.findByRole('button', { name: 'PDF' }))
    await waitFor(() => expect(createObjectURL).toHaveBeenCalledOnce())

    fireEvent.click(screen.getByRole('button', { name: 'Anular' }))
    const dialog = screen.getByRole('dialog', { name: 'Anular la factura SETP990' })
    const confirm = within(dialog).getByRole('button', { name: 'Anular' })
    expect(confirm).toBeDisabled()
    type('Motivo', 'Error en el valor')
    fireEvent.click(confirm)
    expect(await screen.findByText('Anulación en validación')).toBeInTheDocument()
    expect(postedBody(fetchMock, '/f1/cancel')).toEqual({ reason: 'Error en el valor' })
    expect(screen.queryByRole('button', { name: 'Anular' })).not.toBeInTheDocument()
  })
})
