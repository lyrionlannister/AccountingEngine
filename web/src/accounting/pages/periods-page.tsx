import { useState } from 'react'
import { CalendarCheck, CalendarPlus, Lock } from 'lucide-react'
import { useAuth } from '../../auth/hooks/use-auth'
import { isAdmin } from '../../companies/utils/role-permissions'
import { DataPanel } from '../../layout/components/data-panel'
import { PageTitle } from '../../layout/components/page-title'
import { QueryBoundary } from '../../layout/components/query-boundary'
import { Badge } from '../../ui/components/badge'
import { Button } from '../../ui/components/button'
import { CloseFiscalYearDialog } from '../components/close-fiscal-year-dialog'
import { ClosePeriodDialog } from '../components/close-period-dialog'
import { CreatePeriodDialog } from '../components/create-period-dialog'
import { Table } from '../../ui/components/table'
import { PERIOD_STATUS_LABELS, PERIOD_STATUS_TONES } from '../constants/period-labels'
import { useCurrentPeriod } from '../hooks/use-current-period'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import type { FiscalYearClosing } from '../types/fiscal-year-closing'
import type { AccountingPeriod } from '../types/period'
import { formatDate } from '../utils/formatters'
import { closableYears } from '../utils/fiscal-years'

export const PeriodsPage = () => {
  const { periods, loading, error, reload, setCurrent } = useCurrentPeriod()
  const [creating, setCreating] = useState(false)
  const { activeCompany } = useAuth()
  const [closing, setClosing] = useState<AccountingPeriod | null>(null)
  const [closingYear, setClosingYear] = useState(false)
  const admin = isAdmin(activeCompany)
  // Sin cierres (o si la lista falla) la sección de ejercicios simplemente no aparece: no bloquea la de períodos.
  const fiscalYears = useApiQuery<FiscalYearClosing[]>('/fiscal-year-closings')
  const closings = fiscalYears.data ?? []
  const years = closableYears(periods, closings)

  return (
    <div className="grid content-start gap-5">
      <PageTitle
        section="Contabilidad"
        title="Períodos contables"
        description="Rango de fechas y estado de cada período."
        actions={
          admin ? (
            <>
              {years.length > 0 && (
                <Button size="md" variant="danger-secondary" onClick={() => setClosingYear(true)}>
                  <CalendarCheck className="size-3.5" aria-hidden />
                  Cerrar ejercicio
                </Button>
              )}
              <Button size="md" variant="primary" onClick={() => setCreating(true)}>
                <CalendarPlus className="size-3.5" aria-hidden />
                Nuevo período
              </Button>
            </>
          ) : undefined
        }
      />

      <DataPanel>
        <QueryBoundary loading={loading && periods.length === 0} error={error} onRetry={reload}>
          <Table
            columns={[
              { key: 'name', header: 'Período', render: (p) => <span className="font-medium">{p.name}</span> },
              {
                key: 'range',
                header: 'Rango',
                render: (p) => (
                  <span className="tabular-nums">
                    {formatDate(p.startDate)} – {formatDate(p.endDate)}
                  </span>
                ),
              },
              { key: 'status', header: 'Estado', render: (p) => <Badge tone={PERIOD_STATUS_TONES[p.status]}>{PERIOD_STATUS_LABELS[p.status]}</Badge> },
              {
                key: 'closedAt',
                header: 'Cerrado el',
                render: (p) => (p.closedAt ? <span className="tabular-nums">{formatDate(p.closedAt.slice(0, 10))}</span> : '—'),
              },
              ...(admin
                ? [
                    {
                      key: 'actions',
                      header: '',
                      align: 'right' as const,
                      render: (p: AccountingPeriod) =>
                        p.status === 'Open' ? (
                          <Button size="sm" variant="danger-secondary" aria-label={`Cerrar ${p.name}`} onClick={() => setClosing(p)}>
                            <Lock className="size-3" aria-hidden />
                            Cerrar
                          </Button>
                        ) : null,
                    },
                  ]
                : []),
            ]}
            rows={periods}
            rowKey={(p) => p.publicId}
            empty="Sin períodos"
          />
        </QueryBoundary>
      </DataPanel>

      {closings.length > 0 && (
        <DataPanel>
          <Table
            columns={[
              { key: 'year', header: 'Ejercicio', render: (c) => <span className="font-medium">Ejercicio {c.year}</span> },
              { key: 'account', header: 'Utilidad acumulada', render: (c) => <span className="font-mono tabular-nums">{c.retainedEarningsAccountCode}</span> },
              { key: 'entries', header: 'Pólizas de cierre', align: 'right', render: (c) => <span className="tabular-nums">{c.journalEntryPublicIds.length}</span> },
              { key: 'closedAt', header: 'Cerrado el', render: (c) => <span className="tabular-nums">{formatDate(c.closedAt.slice(0, 10))}</span> },
            ]}
            rows={closings}
            rowKey={(c) => c.publicId}
          />
        </DataPanel>
      )}

      {creating && (
        <CreatePeriodDialog
          periods={periods}
          onClose={() => setCreating(false)}
          onCreated={(period) => {
            setCreating(false)
            setCurrent(period.publicId)
            reload()
          }}
        />
      )}

      {closingYear && (
        <CloseFiscalYearDialog
          years={years}
          onClose={() => setClosingYear(false)}
          onClosed={() => {
            setClosingYear(false)
            reload()
            fiscalYears.reload()
          }}
        />
      )}

      {closing && (
        <ClosePeriodDialog
          period={closing}
          onClose={() => setClosing(null)}
          onClosed={() => {
            setClosing(null)
            reload()
          }}
        />
      )}
    </div>
  )
}
