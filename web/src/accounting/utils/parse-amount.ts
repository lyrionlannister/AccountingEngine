/** Resultado de leer un importe capturado: centavos enteros, o el motivo por el que no se acepta. */
export type ParsedAmount = { cents: number; error: null } | { cents: 0; error: string }

const PLAIN = /^\d+(\.\d+)?$/
const GROUPED = /^\d{1,3}(,\d{3})+(\.\d+)?$/
const LEADING_POINT = /^\.\d+$/

export const AMOUNT_COMMA_ERROR = 'Usa punto para los decimales (100.50). La coma solo separa miles: 1,500.50.'
export const AMOUNT_DECIMALS_ERROR = 'Usa como máximo dos decimales.'
export const AMOUNT_FORMAT_ERROR = 'Escribe solo números, con punto decimal: 1,500.50.'

/**
 * Lee un importe con la convención mexicana: punto decimal y coma de miles bien agrupada ("1,500.50"). Nunca
 * reinterpreta en silencio: "100,50" no se convierte en 10050 ni en 100.50, se rechaza con un mensaje que explica la
 * regla. Vacío es 0 sin error (la línea todavía no tiene importe).
 */
export const AMOUNT_POINT_ERROR = 'Usa coma para los decimales (100,50). El punto solo separa miles: 1.500,50.'
export const AMOUNT_FORMAT_ERROR_CO = 'Escribe solo números, con coma decimal: 1.500,50.'

/** Colombia: punto de miles y coma decimal ("1.500,50"); "1.500" son mil quinientos, nunca 1.50. */
const parseAmountCo = (raw: string): ParsedAmount => {
  const text = raw.trim()
  if (text === '') return { cents: 0, error: null }
  const plain = /^\d+(,\d+)?$/.test(text) || /^,\d+$/.test(text)
  const grouped = /^\d{1,3}(\.\d{3})+(,\d+)?$/.test(text)
  if (!plain && !grouped) {
    if (text.includes('.') && /^[\d.,]+$/.test(text)) return { cents: 0, error: AMOUNT_POINT_ERROR }
    return { cents: 0, error: AMOUNT_FORMAT_ERROR_CO }
  }
  const [integerPart, decimals = ''] = text.replace(/\./g, '').split(',')
  if (decimals.length > 2) return { cents: 0, error: AMOUNT_DECIMALS_ERROR }
  const cents = Number(integerPart || '0') * 100 + Number(decimals.padEnd(2, '0'))
  if (!Number.isSafeInteger(cents)) return { cents: 0, error: AMOUNT_FORMAT_ERROR_CO }
  return { cents, error: null }
}

export const parseAmount = (raw: string, countryCode?: string | null): ParsedAmount => {
  if (countryCode === 'CO') return parseAmountCo(raw)
  const text = raw.trim()
  if (text === '') return { cents: 0, error: null }

  const plain = PLAIN.test(text) || LEADING_POINT.test(text)
  const grouped = GROUPED.test(text)
  if (!plain && !grouped) {
    if (text.includes(',') && /^[\d.,]+$/.test(text)) return { cents: 0, error: AMOUNT_COMMA_ERROR }
    return { cents: 0, error: AMOUNT_FORMAT_ERROR }
  }

  const [integerPart, decimals = ''] = text.replace(/,/g, '').split('.')
  if (decimals.length > 2) return { cents: 0, error: AMOUNT_DECIMALS_ERROR }

  // Se arma con enteros, sin pasar por punto flotante: "0.29" * 100 daría 28.999…
  const cents = Number(integerPart || '0') * 100 + Number(decimals.padEnd(2, '0'))
  if (!Number.isSafeInteger(cents)) return { cents: 0, error: AMOUNT_FORMAT_ERROR }
  return { cents, error: null }
}
