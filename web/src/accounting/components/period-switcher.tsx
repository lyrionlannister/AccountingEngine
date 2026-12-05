import { Badge } from '../../ui/components/badge'
import { Select } from '../../ui/components/select'
import { PERIOD_STATUS_TONES } from '../constants/period-labels'
import { useCurrentPeriod } from '../hooks/use-current-period'

/** Selector del período en curso para el header. Solo muestra datos reales: sin períodos lo dice. */
export const PeriodSwitcher = () => {
  const { periods, current, setCurrent, loading } = useCurrentPeriod()

  if (loading && periods.length === 0) return null
  if (!current) return <Badge tone="neutral">Sin períodos</Badge>

  return (
    <div className="flex items-center gap-2">
      <span className="hidden lg:inline-flex">
        <Badge tone={PERIOD_STATUS_TONES[current.status]}>{current.status === 'Open' ? 'Período abierto' : 'Período cerrado'}</Badge>
      </span>
      <Select aria-label="Período en curso" value={current.publicId} onChange={(e) => setCurrent(e.target.value)} className="w-40">
        {periods.map((p) => (
          <option key={p.publicId} value={p.publicId}>
            {p.name}
          </option>
        ))}
      </Select>
    </div>
  )
}
