import { encode } from 'uqr'

/** Código QR como trazo SVG de una sola pieza: `size` es el lado del `viewBox`, con el margen de 4 módulos que pide el estándar. */
export const qrPath = (text: string): { size: number; path: string } => {
  const { size, data } = encode(text, { border: 4 })
  const path = data.flatMap((row, y) => row.map((dark, x) => (dark ? `M${x} ${y}h1v1h-1z` : ''))).join('')
  return { size, path }
}
