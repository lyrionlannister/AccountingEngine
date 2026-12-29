import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { JournalBalanceT } from '../../src/accounting/components/journal-balance-t'

describe('Cuenta T de cuadre vivo', () => {
  it('muestra débito, crédito y la diferencia', () => {
    render(<JournalBalanceT debitCents={100000} creditCents={40000} debitLabel="Débito" creditLabel="Crédito" balancedLabel="Cuadrado" countryCode="CO" />)
    expect(screen.getByTestId('balance-t-debit')).toHaveTextContent('1.000,00')
    expect(screen.getByTestId('balance-t-credit')).toHaveTextContent('400,00')
    expect(screen.getByText(/Diferencia: 600,00/)).toBeInTheDocument()
  })

  it('marca cuadrado cuando débito y crédito coinciden', () => {
    render(<JournalBalanceT debitCents={50000} creditCents={50000} debitLabel="Débito" creditLabel="Crédito" balancedLabel="Cuadrado" countryCode="CO" />)
    expect(screen.getByText('Cuadrado')).toBeInTheDocument()
  })
})
