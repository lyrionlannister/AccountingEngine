import type { MonthlyFlowChartProps } from '../props/monthly-flow-chart-props'
import { formatMoney } from '../utils/formatters'
import { localeForCountry } from '../utils/locale'

const WIDTH = 640
const HEIGHT = 220
const TOP = 18
const BOTTOM = 30
const SIDE = 12

const monthLabel = (year: number, month: number, countryCode?: string | null): string =>
  new Intl.DateTimeFormat(localeForCountry(countryCode), { month: 'short', timeZone: 'UTC' })
    .format(new Date(Date.UTC(year, month - 1, 1)))
    .replace('.', '')

/**
 * Gráfica propia de barras agrupadas (ingresos contra gastos por mes) en SVG, sin librería: escala al mayor
 * valor absoluto de la serie y admite meses negativos bajando de la línea base. Los valores exactos van en la
 * tabla para lectores de pantalla y en el título de cada barra.
 */
export const MonthlyFlowChart = ({ months, currencyCode, countryCode }: MonthlyFlowChartProps) => {
  const maxAbs = Math.max(1, ...months.flatMap((m) => [Math.abs(m.revenue), Math.abs(m.expenses)]))
  const hasNegative = months.some((m) => m.revenue < 0 || m.expenses < 0)
  const plotHeight = HEIGHT - TOP - BOTTOM
  const baseline = hasNegative ? TOP + plotHeight / 2 : TOP + plotHeight
  const scale = (hasNegative ? plotHeight / 2 : plotHeight) / maxAbs
  const slot = (WIDTH - SIDE * 2) / Math.max(1, months.length)
  const barWidth = Math.min(26, slot / 3)

  const bar = (value: number, x: number, fill: string, label: string) => {
    const height = Math.max(value === 0 ? 0 : 2, Math.abs(value) * scale)
    const y = value >= 0 ? baseline - height : baseline
    return (
      <rect key={label} x={x} y={y} width={barWidth} height={height} rx={2} fill={fill}>
        <title>{`${label}: ${formatMoney(value, currencyCode, countryCode)}`}</title>
      </rect>
    )
  }

  return (
    <div className="grid gap-2">
      <div className="flex flex-wrap gap-4 text-[11.5px] text-muted" aria-hidden>
        <span className="flex items-center gap-1.5">
          <span className="size-2.5 rounded-sm bg-chart-1" /> Ingresos
        </span>
        <span className="flex items-center gap-1.5">
          <span className="size-2.5 rounded-sm bg-chart-2" /> Gastos
        </span>
      </div>
      <svg
        viewBox={`0 0 ${WIDTH} ${HEIGHT}`}
        className="h-auto w-full"
        role="img"
        aria-label={`Ingresos contra gastos de los últimos ${months.length} meses`}
        data-testid="monthly-flow-chart"
      >
        <line x1={SIDE} x2={WIDTH - SIDE} y1={baseline} y2={baseline} stroke="var(--line)" strokeWidth={1} />
        {months.map((m, i) => {
          const center = SIDE + slot * i + slot / 2
          const label = monthLabel(m.year, m.month, countryCode)
          return (
            <g key={`${m.year}-${m.month}`}>
              {bar(m.revenue, center - barWidth - 2, 'var(--chart-1)', `Ingresos ${label} ${m.year}`)}
              {bar(m.expenses, center + 2, 'var(--chart-2)', `Gastos ${label} ${m.year}`)}
              <text x={center} y={HEIGHT - 10} textAnchor="middle" fontSize={11} fill="var(--muted)">
                {label}
              </text>
            </g>
          )
        })}
      </svg>
      <table className="sr-only">
        <caption>Ingresos y gastos por mes en {currencyCode}</caption>
        <thead>
          <tr>
            <th>Mes</th>
            <th>Ingresos</th>
            <th>Gastos</th>
          </tr>
        </thead>
        <tbody>
          {months.map((m) => (
            <tr key={`${m.year}-${m.month}`}>
              <td>{`${monthLabel(m.year, m.month, countryCode)} ${m.year}`}</td>
              <td>{formatMoney(m.revenue, currencyCode, countryCode)}</td>
              <td>{formatMoney(m.expenses, currencyCode, countryCode)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}
