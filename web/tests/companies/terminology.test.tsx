import { screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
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

  it.each([
    ['MX', 'Pólizas', 'Nueva póliza'],
    ['CO', 'Comprobantes', 'Nuevo comprobante'],
    ['PE', 'Asientos', 'Nuevo asiento'],
  ])('%s usa "%s"', async (country, plural, newLabel) => {
    withCountry(country)

    renderAppAt('/panel')

    await waitFor(() => expect(screen.getAllByRole('link', { name: plural }).length).toBeGreaterThan(0))
    expect(screen.getAllByRole('button', { name: newLabel }).length).toBeGreaterThan(0)
  })
})
