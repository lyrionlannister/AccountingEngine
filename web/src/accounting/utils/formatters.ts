const DATE_FORMATTER = new Intl.DateTimeFormat('es-MX', { day: '2-digit', month: 'short', year: 'numeric', timeZone: 'UTC' })

/**
 * Formatea un DateOnly del API (`yyyy-MM-dd`). Se interpreta y se formatea en UTC: `new Date('2026-01-01')`
 * en la zona local de México mostraría el 31 de diciembre.
 */
export const formatDate = (isoDate: string): string => {
  const [year, month, day] = isoDate.split('-').map(Number)
  return DATE_FORMATTER.format(new Date(Date.UTC(year, month - 1, day)))
}

export const formatMoney = (amount: number, currencyCode: string): string =>
  new Intl.NumberFormat('es-MX', { style: 'currency', currency: currencyCode, minimumFractionDigits: 2 }).format(amount)

/** Importe a centavos enteros: sumar y comparar en centavos evita los errores de punto flotante (D-W5). */
export const toCents = (amount: number): number => Math.round(amount * 100)
