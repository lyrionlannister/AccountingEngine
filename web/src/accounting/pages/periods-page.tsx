import { useState } from 'react'
import { Lock } from 'lucide-react'
import { useAuth } from '../../auth/hooks/use-auth'
import { isAdmin } from '../../companies/utils/role-permissions'
import { DataPanel } from '../../layout/components/data-panel'
import { PageTitle } from '../../layout/components/page-title'
import { QueryBoundary } from '../../layout/components/query-boundary'
import { Badge } from '../../ui/components/badge'
import { Button } from '../../ui/components/button'
import { ClosePeriodDialog } from '../components/close-period-dialog'
import { Table } from '../../ui/components/table'
import { PERIOD_STATUS_LABELS, PERIOD_STATUS_TONES } from '../constants/period-labels'
import { useCurrentPeriod } from '../hooks/use-current-period'
import type { AccountingPeriod } from '../types/period'
import { formatDate } from '../utils/formatters'

export const PeriodsPage = () => {
  const { periods, loading, error, reload } = useCurrentPeriod()
  const { activeCompany } = useAuth()
  const [closing, setClosing] = useState<AccountingPeriod | null>(null)
  const admin = isAdmin(activeCompany)

  return (
    <div className="grid content-start gap-5">
      <PageTitle section="Contabilidad" title="Períodos contables" description="Rango de fechas y estado de cada período." />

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
