import { describe, expect, it } from 'vitest'
import { formatDate, formatMoney, toCents } from '../../src/accounting/utils/formatters'

describe('formatters', () => {
  it('formatDate no corre el día en ninguna zona horaria', () => {
    const text = formatDate('2026-01-01')
    expect(text).toContain('01')
    expect(text).toContain('2026')
    expect(text).not.toContain('31')
    expect(text).not.toContain('2025')
  })

  it('formatMoney usa la moneda indicada con dos decimales', () => {
    expect(formatMoney(1234.5, 'MXN')).toBe('$1,234.50')
    expect(formatMoney(0, 'MXN')).toBe('$0.00')
  })

  it('toCents evita errores de punto flotante', () => {
    expect(toCents(0.1) + toCents(0.2)).toBe(toCents(0.3))
    expect(toCents(1500.5)).toBe(150050)
    expect(toCents(19.99)).toBe(1999)
  })
})
