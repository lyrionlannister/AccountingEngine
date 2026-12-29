import { fireEvent, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { fileNameFromDisposition } from '../../src/lib/http'
import { calledUrls, mockApi, paged, renderAppAt } from '../helpers/render-app'

const co = { publicId: 'c-acme', name: 'Acme S.A.S.', countryCode: 'CO', isActive: true }
const febrero = { publicId: 'p-feb', name: 'Febrero 2027', startDate: '2027-02-01', endDate: '2027-02-28', status: 'Open', closedAt: null, closedBy: null }
const venta = {
  publicId: 'je-1', voucherTypeCode: 'CC', entryDate: '2027-02-10', sequenceNumber: 12, status: 'Posted',
  description: 'Venta de contado', sourceModule: null, sourceReference: null,
}

describe('Exportación de comprobantes', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    vi.restoreAllMocks()
    sessionStorage.clear()
  })

  it('descarga Excel autenticado con los filtros y el nombre seguro del servidor', async () => {
    const fetchMock = mockApi([
      { match: (u) => u.endsWith('/api/companies/c-acme'), body: co },
      { match: (u) => u.includes('/accounting-periods'), body: paged([febrero]) },
      { match: (u) => u.includes('/voucher-types'), body: paged([]) },
      { match: (u) => u.includes('/accounts'), body: paged([]) },
      {
        match: (u) => u.includes('/journal-entries/export'),
        body: 'PK-archivo',
        headers: { 'Content-Disposition': 'attachment; filename="comprobantes-20270228-120000.xlsx"' },
      },
      { match: (u) => u.includes('/journal-entries'), body: paged([venta]) },
    ])
    const downloads: string[] = []
    vi.stubGlobal('URL', { ...URL, createObjectURL: vi.fn(() => 'blob:export'), revokeObjectURL: vi.fn() })
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
      downloads.push(this.download)
    })

    renderAppAt('/polizas')
    await waitFor(() => expect(screen.getByText('Venta de contado')).toBeInTheDocument())
    fireEvent.click(screen.getByRole('button', { name: 'Exportar comprobantes a Excel' }))

    await waitFor(() => expect(downloads).toEqual(['comprobantes-20270228-120000.xlsx']))
    expect(calledUrls(fetchMock)).toContain(
      '/api/companies/c-acme/journal-entries/export?period=p-feb&order=desc&format=xlsx',
    )
  })

  it('muestra el error del servidor si la exportación supera el límite', async () => {
    mockApi([
      { match: (u) => u.endsWith('/api/companies/c-acme'), body: co },
      { match: (u) => u.includes('/accounting-periods'), body: paged([febrero]) },
      { match: (u) => u.includes('/voucher-types'), body: paged([]) },
      { match: (u) => u.includes('/accounts'), body: paged([]) },
      {
        match: (u) => u.includes('/journal-entries/export'),
        status: 422,
        body: { title: 'Datos no válidos', detail: 'La exportación tiene 20000 filas y el límite es 10000.' },
      },
      { match: (u) => u.includes('/journal-entries'), body: paged([venta]) },
    ])

    renderAppAt('/polizas')
    await waitFor(() => expect(screen.getByText('Venta de contado')).toBeInTheDocument())
    fireEvent.click(screen.getByRole('button', { name: 'Exportar comprobantes a PDF' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('el límite es 10000')
  })
})

describe('fileNameFromDisposition', () => {
  it('acepta filename y filename* y descarta rutas', () => {
    expect(fileNameFromDisposition('attachment; filename="libro-mayor-110505.xlsx"')).toBe('libro-mayor-110505.xlsx')
    expect(fileNameFromDisposition("attachment; filename*=UTF-8''balance%20febrero.pdf")).toBe('balance febrero.pdf')
    expect(fileNameFromDisposition('attachment; filename="../../etc/passwd"')).toBe('passwd')
    expect(fileNameFromDisposition(null)).toBeNull()
  })
})
