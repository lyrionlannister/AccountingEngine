import { screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { DEFAULT_TERMINOLOGY, TERMINOLOGY_BY_COUNTRY } from '../../src/companies/constants/terminology'
import { mockApi, paged, renderAppAt } from '../helpers/render-app'

const withCountry = (countryCode: string) =>
  mockApi([
    { match: (u) => u.endsWith('/api/companies/c-acme'), body: { publicId: 'c-acme', name: 'Acme', countryCode, isActive: true } },
    { match: (u) => u.includes('/accounting-periods'), body: paged([]) },
  ])

describe('Terminología por país', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  it('el diccionario MX usa términos mexicanos', () => {
    const mx = TERMINOLOGY_BY_COUNTRY.MX
    expect(mx.entries).toBe('Pólizas')
    expect(mx.trialBalance).toBe('Balanza de comprobación')
    expect(mx.sequence).toBe('Folio')
    expect(mx.voucherType).toBe('Tipo de póliza')
    expect(mx.chartOfAccounts).toBe('Catálogo de cuentas')
    expect(mx.debit).toBe('Debe')
    expect(mx.credit).toBe('Haber')
    expect(mx.equity).toBe('Capital')
    expect(mx.postedStatus).toBe('Contabilizada')
    expect(mx.reversalNoun).toBe('Reversa')
  })

  it('el diccionario CO usa términos colombianos', () => {
    const co = TERMINOLOGY_BY_COUNTRY.CO
    expect(co.entries).toBe('Comprobantes')
    expect(co.entryFull).toBe('Comprobante de contabilidad')
    expect(co.trialBalance).toBe('Balance de comprobación')
    expect(co.sequence).toBe('Consecutivo')
    expect(co.voucherType).toBe('Tipo de comprobante')
    expect(co.chartOfAccounts).toBe('Plan Único de Cuentas (PUC)')
    expect(co.accountsNav).toBe('PUC')
    expect(co.debit).toBe('Débito')
    expect(co.credit).toBe('Crédito')
    expect(co.equity).toBe('Patrimonio')
    expect(co.costCenters).toBe('Centros de costos')
    expect(co.thirdParty).toBe('Tercero')
    expect(co.opening).toBe('Saldos iniciales')
    expect(co.postedStatus).toBe('Contabilizado')
    expect(co.reversalNoun).toBe('Reversión')
  })

  it('MX y CO cubren las mismas claves que el diccionario neutro', () => {
    expect(Object.keys(TERMINOLOGY_BY_COUNTRY.MX).sort()).toEqual(Object.keys(DEFAULT_TERMINOLOGY).sort())
    expect(Object.keys(TERMINOLOGY_BY_COUNTRY.CO).sort()).toEqual(Object.keys(DEFAULT_TERMINOLOGY).sort())
  })

  it.each([
    ['MX', 'Pólizas', 'Nueva póliza', 'Balanza', 'Cuentas', 'Apertura'],
    ['CO', 'Comprobantes', 'Nuevo comprobante', 'Balance', 'PUC', 'Saldos iniciales'],
    ['PE', 'Asientos', 'Nuevo asiento', 'Balance', 'Cuentas', 'Apertura'],
  ])('%s usa "%s" en el menú', async (country, plural, newLabel, trialBalance, accounts, opening) => {
    withCountry(country)

    renderAppAt('/panel')

    await waitFor(() => expect(screen.getAllByRole('link', { name: plural }).length).toBeGreaterThan(0))
    expect(screen.getAllByRole('button', { name: newLabel }).length).toBeGreaterThan(0)
    expect(screen.getAllByRole('link', { name: trialBalance }).length).toBeGreaterThan(0)
    expect(screen.getAllByRole('link', { name: accounts }).length).toBeGreaterThan(0)
    expect(screen.getAllByRole('link', { name: opening }).length).toBeGreaterThan(0)
  })

  it.each([
    ['MX', 'Balanza de comprobación', 'Debe', 'Haber', 'Cuadrada'],
    ['CO', 'Balance de comprobación', 'Débito', 'Crédito', 'Cuadrado'],
  ])('%s muestra su reporte de saldos con sus columnas', async (country, title, debit, credit, balanced) => {
    const enero = { publicId: 'p-ene', name: 'Enero 2027', startDate: '2027-01-01', endDate: '2027-01-31', status: 'Open', closedAt: null, closedBy: null }
    mockApi([
      { match: (u) => u.endsWith('/api/companies/c-acme'), body: { publicId: 'c-acme', name: 'Acme', countryCode: country, isActive: true } },
      { match: (u) => u.includes('/accounting-periods'), body: paged([enero]) },
      {
        match: (u) => u.includes('/trial-balance'),
        body: {
          ...paged([
            {
              accountPublicId: 'a-1105', accountCode: '1105', accountName: 'Caja', nature: 'Debit', type: 'Asset',
              openingDebit: 1000, openingCredit: 0, debitTotal: 250, creditTotal: 0, calculatedAt: null,
            },
          ]),
          totals: { openingDebit: 1000, openingCredit: 0, debitTotal: 250, creditTotal: 250 },
        },
      },
    ])

    renderAppAt('/balanza')

    await waitFor(() => expect(screen.getByRole('heading', { name: title })).toBeInTheDocument())
    await screen.findByText('Caja')
    expect(screen.getByText(debit)).toBeInTheDocument()
    expect(screen.getByText(credit)).toBeInTheDocument()
    expect(screen.getByText(balanced)).toBeInTheDocument()
  })

  it.each([
    ['MX', 'Pólizas', 'Folio', 'Tipo de póliza', 'Contabilizada'],
    ['CO', 'Comprobantes', 'Consecutivo', 'Tipo de comprobante', 'Contabilizado'],
  ])('%s lista sus registros con su número y estado', async (country, title, sequence, voucherType, status) => {
    const marzo = { publicId: 'p-mar', name: 'Marzo 2027', startDate: '2027-03-01', endDate: '2027-03-31', status: 'Open', closedAt: null, closedBy: null }
    mockApi([
      { match: (u) => u.endsWith('/api/companies/c-acme'), body: { publicId: 'c-acme', name: 'Acme', countryCode: country, isActive: true } },
      { match: (u) => u.includes('/accounting-periods'), body: paged([marzo]) },
      { match: (u) => u.includes('/voucher-types'), body: paged([]) },
      {
        match: (u) => u.includes('/journal-entries'),
        body: paged([
          {
            publicId: 'je-1', voucherTypeCode: 'DIA', entryDate: '2027-03-15', sequenceNumber: 7, status: 'Posted',
            description: 'Venta de contado', sourceModule: null, sourceReference: null,
          },
        ]),
      },
    ])

    renderAppAt('/polizas')

    await waitFor(() => expect(screen.getByRole('heading', { name: title })).toBeInTheDocument())
    await screen.findByText('Venta de contado')
    expect(screen.getByText(sequence)).toBeInTheDocument()
    expect(screen.getByLabelText(voucherType)).toBeInTheDocument()
    expect(screen.getByRole('cell', { name: status })).toBeInTheDocument()
  })
})
