import type { Subscription } from '../types/billing'

/** Precio en pesos colombianos sin decimales, formato es-CO: $ 49.900 COP. */
export const formatCop = (amount: number): string =>
  `${new Intl.NumberFormat('es-CO', {
    style: 'currency',
    currency: 'COP',
    minimumFractionDigits: 0,
    maximumFractionDigits: 0,
  }).format(amount)} COP`

export const formatBillingDate = (iso: string | null): string =>
  iso
    ? new Intl.DateTimeFormat('es-CO', { day: '2-digit', month: 'short', year: 'numeric' }).format(new Date(iso))
    : '—'

export const subscriptionStatusLabel = (status: Subscription['status']): string =>
  ({
    Trial: 'En prueba gratuita',
    Active: 'Activa',
    Grace: 'En gracia por pago rechazado',
    Expired: 'Vencida',
    Cancelled: 'Cancelada',
  })[status]

/** El HTML del challenge 3DS de Wompi puede venir con entidades escapadas; se decodifica antes del iframe. */
export const decodeThreeDsHtml = (html: string): string => {
  const textarea = document.createElement('textarea')
  textarea.innerHTML = html
  return textarea.value
}

export const wompiBaseUrl = (environment: string): string =>
  environment === 'production' ? 'https://production.wompi.co/v1' : 'https://sandbox.wompi.co/v1'
