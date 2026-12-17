import { localeForCountry } from './locale'

const dateFormatter = (countryCode?: string | null) => new Intl.DateTimeFormat(localeForCountry(countryCode), { day: '2-digit', month: 'short', year: 'numeric', timeZone: 'UTC' })

/**
 * Formatea un DateOnly del API (`yyyy-MM-dd`). Se interpreta y se formatea en UTC: `new Date('2026-01-01')`
 * en la zona local de México mostraría el 31 de diciembre.
 */
export const formatDate = (isoDate: string, countryCode?: string | null): string => {
  const [year, month, day] = isoDate.split('-').map(Number)
  return dateFormatter(countryCode).format(new Date(Date.UTC(year, month - 1, day)))
}

export const formatMoney = (amount: number, currencyCode: string, countryCode?: string | null): string =>
  new Intl.NumberFormat(localeForCountry(countryCode), { style: 'currency', currency: currencyCode, minimumFractionDigits: 2 }).format(amount)

const amountFormatter = (countryCode?: string | null) =>
  new Intl.NumberFormat(localeForCountry(countryCode), { minimumFractionDigits: 2, maximumFractionDigits: 2 })

/** Importe de libro (sin símbolo de moneda): las columnas Debe/Haber ya dicen qué son. */
export const formatAmount = (amount: number, countryCode?: string | null): string => amountFormatter(countryCode).format(amount)

/** Formatea centavos enteros como importe de libro. */
export const formatCents = (cents: number, countryCode?: string | null): string => amountFormatter(countryCode).format(cents / 100)

/** Importe a centavos enteros: sumar y comparar en centavos evita los errores de punto flotante (D-W5). */
export const toCents = (amount: number): number => Math.round(amount * 100)

/** Saldo neto en centavos con su sentido: "1,000.00 D" (deudor) o "250.00 A" (acreedor); cero sin marca. */
export const formatBalanceCents = (netDebitCents: number, countryCode?: string | null): string => {
  if (netDebitCents === 0) return formatCents(0, countryCode)
  return `${formatCents(Math.abs(netDebitCents), countryCode)} ${netDebitCents > 0 ? 'D' : 'A'}`
}

const dateTimeFormatter = (countryCode?: string | null) => new Intl.DateTimeFormat(localeForCountry(countryCode), { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' })

/** Momento de un evento (ISO con zona) en la hora local de quien consulta. */
export const formatDateTime = (isoDateTime: string, countryCode?: string | null): string => dateTimeFormatter(countryCode).format(new Date(isoDateTime))

const timeFormatter = (countryCode?: string | null) => new Intl.DateTimeFormat(localeForCountry(countryCode), { hour: '2-digit', minute: '2-digit' })

/** Hora local (HH:MM) de un instante en milisegundos. */
export const formatTime = (epochMs: number, countryCode?: string | null): string => timeFormatter(countryCode).format(new Date(epochMs))
