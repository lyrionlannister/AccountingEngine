import type { KpiCardProps } from '../props/kpi-card-props'
import { formatCents } from '../utils/formatters'

export const KpiCard = ({ label, cents, testId, countryCode }: KpiCardProps) => {
  return (
    <div className="grid gap-1 rounded-md border border-line bg-surface p-4.5 shadow-card">
      <span className="font-mono text-[10.5px] tracking-wider text-muted uppercase">{label}</span>
      <span data-testid={testId} className={`font-mono text-[22px] font-semibold tabular-nums ${cents < 0 ? 'text-error-text' : 'text-text'}`}>
        {cents < 0 ? `−${formatCents(-cents, countryCode)}` : formatCents(cents, countryCode)}
      </span>
    </div>
  )
}
