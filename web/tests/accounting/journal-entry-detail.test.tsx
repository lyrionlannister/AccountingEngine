import { fireEvent, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { accountRoutes, calledUrls, mockApi, paged, renderAppAt } from '../helpers/render-app'

const mx = { publicId: 'c-acme', name: 'Acme', countryCode: 'MX', isActive: true }
const line = (accountCode: string, accountName: string, debitAmount: number, creditAmount: number) => ({
  accountPublicId: `a-${accountCode}`, accountCode, accountName, costCenterPublicId: null, partyPublicId: null,
  currencyCode: 'MXN', debitAmount, creditAmount, description: null,
})
const detail = {
  publicId: 'je-1', voucherTypePublicId: 'vt-dia', voucherTypeCode: 'DIA', accountingPeriodPublicId: 'p-mar',
  accountingPeriodName: 'Marzo 2027', entryDate: '2027-03-15', sequenceNumber: 7, status: 'Posted',
  description: 'Venta de contado', sourceModule: null, sourceReference: null, reversalOfEntryPublicId: 'je-0',
  postedAt: '2027-03-15T18:00:00Z', postedBy: '7',
  // 0.1 + 0.2 en punto flotante no da 0.3: los totales deben sumarse en centavos.
  lines: [line('1105', 'Caja', 0.1, 0), line('1106', 'Bancos', 0.2, 0), line('4105', 'Ventas', 0, 0.3)],
}

const api = (detailResponse: { status?: number; body: unknown }) =>
  mockApi([
    { match: (u) => u.endsWith('/api/companies/c-acme'), body: mx },
    { match: (u) => u.includes('/accounting-periods'), body: paged([]) },
    { match: (u) => u.includes('/journal-entries/je-1'), ...detailResponse },
  ])

describe('Detalle de póliza', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('muestra cabecera, líneas con debe y haber, y totales cuadrados en centavos', async () => {
    api({ body: detail })

    renderAppAt('/polizas/je-1')

    await waitFor(() => expect(screen.getByRole('heading', { name: 'Póliza DIA 7' })).toBeInTheDocument())
    expect(screen.getByText('Venta de contado')).toBeInTheDocument()
    expect(screen.getByText('Marzo 2027')).toBeInTheDocument()
    expect(screen.getByText('Caja')).toBeInTheDocument()
    expect(screen.getByText('1105')).toBeInTheDocument()
    expect(screen.getByTestId('total-debit')).toHaveTextContent('0.30')
    expect(screen.getByTestId('total-credit')).toHaveTextContent('0.30')
    expect(screen.getByText('Cuadrada')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: /original/i })).toHaveAttribute('href', '/polizas/je-0')
  })

  it('un 404 dice "Póliza no encontrada"', async () => {
    api({ status: 404, body: { title: 'Asiento contable no encontrado' } })

    renderAppAt('/polizas/je-1')

    await waitFor(() => expect(screen.getByText('Póliza no encontrada')).toBeInTheDocument())
  })
})

const reversed = { ...detail, publicId: 'je-2', sequenceNumber: 8, description: 'Reversa de póliza DIA 7', reversalOfEntryPublicId: 'je-1' }

const marzo = { publicId: 'p-mar', name: 'Marzo 2027', startDate: '2027-03-01', endDate: '2027-03-31', status: 'Open', closedAt: null, closedBy: null }
const ledgerAccount = (publicId: string, isActive = true) => ({
  publicId, code: publicId.slice(2), name: publicId, nature: 'Debit', type: 'Asset', parentPublicId: null, allowsPosting: true,
  requiresCostCenter: false, requiresParty: false, isActive,
})
const activeAccounts = [ledgerAccount('a-1105'), ledgerAccount('a-1106'), ledgerAccount('a-4105')]

const reverseApi = (reversalResponse: { status?: number; body: unknown }, accounts = activeAccounts, period = marzo) =>
  mockApi([
    { match: (u) => u.endsWith('/api/companies/c-acme'), body: mx },
    { match: (u) => u.includes('/recalculation'), body: {} },
    { match: (u) => u.includes('/accounting-periods'), body: paged([period]) },
    ...accountRoutes(accounts),
    { match: (u) => u.endsWith('/journal-entries/je-1/reversal'), ...reversalResponse },
    { match: (u) => u.endsWith('/journal-entries/je-1'), body: { ...detail, reversalOfEntryPublicId: null } },
    { match: (u) => u.endsWith('/journal-entries/je-2'), body: reversed },
  ])

describe('Reversa de póliza', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('revierte y abre la póliza nueva, sin pedir recálculos (el API ya los hace)', async () => {
    const fetchMock = reverseApi({ status: 201, body: { publicId: 'je-2' } })
    renderAppAt('/polizas/je-1')

    fireEvent.click(await screen.findByRole('button', { name: 'Reversar' }))
    expect(screen.getByLabelText('Descripción')).toHaveValue('Reversa de póliza DIA 7')
    expect(screen.getByLabelText('Fecha')).toHaveValue('2027-03-15')
    fireEvent.click(screen.getByRole('button', { name: 'Confirmar reversa' }))

    await waitFor(() => expect(screen.getByRole('heading', { name: 'Póliza DIA 8' })).toBeInTheDocument())
    const post = fetchMock.mock.calls.find((c) => String(c[0]).endsWith('/reversal'))!
    expect(JSON.parse(post[1].body)).toEqual({ entryDate: '2027-03-15', description: 'Reversa de póliza DIA 7' })
    expect(calledUrls(fetchMock).some((u) => u.includes('/recalculation'))).toBe(false)
  })

  it('un error del backend se muestra dentro del diálogo', async () => {
    reverseApi({ status: 409, body: { title: 'El asiento ya fue revertido', detail: 'Este asiento contable ya tiene una reversión registrada; no se puede revertir dos veces.' } })
    renderAppAt('/polizas/je-1')

    fireEvent.click(await screen.findByRole('button', { name: 'Reversar' }))
    fireEvent.click(screen.getByRole('button', { name: 'Confirmar reversa' }))

    const dialog = await screen.findByRole('dialog')
    await waitFor(() => expect(dialog).toHaveTextContent('no se puede revertir dos veces'))
  })

  it.each([
    ['Viewer', 2, 'Posted'],
    ['borrador', 0, 'Draft'],
    ['anulada', 0, 'Voided'],
  ])('no se ofrece a %s', async (_case, role, status) => {
    mockApi([
      { match: (u) => u.endsWith('/api/companies/c-acme'), body: mx },
      { match: (u) => u.includes('/accounting-periods'), body: paged([]) },
      { match: (u) => u.endsWith('/journal-entries/je-1'), body: { ...detail, status } },
    ])

    renderAppAt('/polizas/je-1', role as number)

    await screen.findByRole('heading', { name: 'Póliza DIA 7' })
    expect(screen.queryByRole('button', { name: 'Reversar' })).not.toBeInTheDocument()
  })
})

describe('Reversa de póliza: validaciones antes de enviar', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  const reversalCalls = (fetchMock: ReturnType<typeof vi.fn>) => calledUrls(fetchMock).filter((u) => u.endsWith('/reversal'))

  it('una fecha fuera del período de la original se marca en pantalla y no deja confirmar', async () => {
    const fetchMock = reverseApi({ status: 201, body: { publicId: 'je-2' } })
    renderAppAt('/polizas/je-1')

    fireEvent.click(await screen.findByRole('button', { name: 'Reversar' }))
    await waitFor(() => expect(screen.getByText('Dentro de Marzo 2027.')).toBeInTheDocument())
    fireEvent.change(screen.getByLabelText('Fecha'), { target: { value: '2027-04-02' } })

    expect(screen.getByText(/La fecha debe caer dentro de Marzo 2027/)).toBeInTheDocument()
    expect(screen.getByLabelText('Fecha')).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByRole('button', { name: 'Confirmar reversa' })).toBeDisabled()
    fireEvent.submit(document.getElementById('reverse-entry-form')!)

    fireEvent.change(screen.getByLabelText('Fecha'), { target: { value: '' } })
    expect(screen.getByText('Indica la fecha de la reversa.')).toBeInTheDocument()
    expect(reversalCalls(fetchMock)).toEqual([])
  })

  it('si el período de la original ya está cerrado lo dice antes de enviar', async () => {
    const fetchMock = reverseApi({ status: 201, body: { publicId: 'je-2' } }, activeAccounts, { ...marzo, status: 'Closed' })
    renderAppAt('/polizas/je-1')

    fireEvent.click(await screen.findByRole('button', { name: 'Reversar' }))

    await waitFor(() => expect(screen.getByText('El período Marzo 2027 está cerrado: reábrelo para poder reversar.')).toBeInTheDocument())
    expect(screen.getByRole('button', { name: 'Confirmar reversa' })).toBeDisabled()
    expect(reversalCalls(fetchMock)).toEqual([])
  })

  it('una cuenta de la original que ya no está activa detiene la reversa y se nombra', async () => {
    const fetchMock = reverseApi({ status: 201, body: { publicId: 'je-2' } }, [ledgerAccount('a-1105'), ledgerAccount('a-1106', false), ledgerAccount('a-4105')])
    renderAppAt('/polizas/je-1')

    fireEvent.click(await screen.findByRole('button', { name: 'Reversar' }))
    await waitFor(() => expect(screen.getByRole('button', { name: 'Confirmar reversa' })).toBeEnabled())
    fireEvent.click(screen.getByRole('button', { name: 'Confirmar reversa' }))

    const dialog = await screen.findByRole('dialog')
    await waitFor(() => expect(dialog).toHaveTextContent('La cuenta 1106 · Bancos ya no está activa o no admite movimientos.'))
    expect(dialog).toHaveTextContent('no se puede reversar mientras siga inactiva. No se envió nada.')
    expect(reversalCalls(fetchMock)).toEqual([])
  })

  it('al reintentar, el error anterior desaparece', async () => {
    let attempts = 0
    vi.stubGlobal(
      'fetch',
      vi.fn().mockImplementation(async (url: string) => {
        const ok = (body: unknown) => new Response(JSON.stringify(body), { status: 200 })
        if (url.endsWith('/api/companies/c-acme')) return ok(mx)
        if (url.includes('/accounting-periods')) return ok(paged([marzo]))
        const account = activeAccounts.find((a) => url.endsWith(`/accounts/${a.publicId}`))
        if (account) return ok(account)
        if (url.endsWith('/reversal')) {
          attempts += 1
          return attempts === 1 ? Promise.reject(new TypeError('Failed to fetch')) : new Promise<Response>(() => {})
        }
        if (url.endsWith('/journal-entries/je-1')) return ok({ ...detail, reversalOfEntryPublicId: null })
        return new Response(JSON.stringify({ title: 'No encontrado' }), { status: 404 })
      }),
    )
    renderAppAt('/polizas/je-1')

    fireEvent.click(await screen.findByRole('button', { name: 'Reversar' }))
    fireEvent.click(screen.getByRole('button', { name: 'Confirmar reversa' }))
    const dialog = await screen.findByRole('dialog')
    await waitFor(() => expect(dialog).toHaveTextContent('No se pudo conectar con el servidor'))

    fireEvent.click(screen.getByRole('button', { name: 'Confirmar reversa' }))

    await waitFor(() => expect(dialog).not.toHaveTextContent('No se pudo conectar con el servidor'))
    expect(attempts).toBe(2)
  })
})

