import { useState } from 'react'
import { CalendarCheck, CalendarPlus, Lock, RotateCcw } from 'lucide-react'
import { useAuth } from '../../auth/hooks/use-auth'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { canRequestReopen, isAdmin } from '../../companies/utils/role-permissions'
import { readTokenClaims } from '../../auth/utils/token-claims'
import { useApiCatalog } from '../../lib/hooks/use-api-catalog'
import { Card } from '../../layout/components/card'
import { DataPanel } from '../../layout/components/data-panel'
import { PageTitle } from '../../layout/components/page-title'
import { QueryBoundary } from '../../layout/components/query-boundary'
import { Badge } from '../../ui/components/badge'
import { Button } from '../../ui/components/button'
import { CloseFiscalYearDialog } from '../components/close-fiscal-year-dialog'
import { ClosePeriodDialog } from '../components/close-period-dialog'
import { CreatePeriodDialog } from '../components/create-period-dialog'
import { RequestReopenDialog } from '../components/request-reopen-dialog'
import { ResolveReopenDialog } from '../components/resolve-reopen-dialog'
import type { AuditTrailEntry, PendingReopenRequest } from '../types/audit-trail'
import { actorLabel } from '../utils/actor-label'
import { pendingReopenRequests } from '../utils/pending-reopen-requests'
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
  const { activeCompany, accessToken } = useAuth()
  const { terms } = useActiveCompany()
  const currentUser = readTokenClaims(accessToken).sub
  const [reopening, setReopening] = useState<AccountingPeriod | null>(null)
  const [resolving, setResolving] = useState<{ request: PendingReopenRequest; approve: boolean } | null>(null)
  const requested = useApiCatalog<AuditTrailEntry>('/audit-trail', { operation: 'PeriodReopenRequested' })
  const resolved = useApiCatalog<AuditTrailEntry>('/audit-trail', { operation: 'PeriodReopenResolved' })
  const pending = pendingReopenRequests([...requested.items, ...resolved.items])
  const reloadReopenRequests = () => {
    requested.reload()
    resolved.reload()
  }
  const [closing, setClosing] = useState<AccountingPeriod | null>(null)
  const [closingYear, setClosingYear] = useState(false)
  const admin = isAdmin(activeCompany)
  // Sin cierres (o si la lista falla) la sección de ejercicios simplemente no aparece: no bloquea la de períodos.
  const fiscalYears = useApiQuery<FiscalYearClosing[]>('/fiscal-year-closings')
  const closings = fiscalYears.data ?? []
  const years = closableYears(periods, closings)
  const closedYears = new Set(closings.map((c) => c.year))
  const canReopen = (p: AccountingPeriod) => p.status === 'Closed' && !closedYears.has(Number(p.endDate.slice(0, 4)))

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
              ...(canRequestReopen(activeCompany)
                ? [
                    {
                      key: 'actions',
                      header: '',
                      align: 'right' as const,
                      render: (p: AccountingPeriod) =>
                        p.status === 'Open' ? (
                          admin ? (
                            <Button size="sm" variant="danger-secondary" aria-label={`Cerrar ${p.name}`} onClick={() => setClosing(p)}>
                              <Lock className="size-3" aria-hidden />
                              Cerrar
                            </Button>
                          ) : null
                        ) : canReopen(p) ? (
                          <Button size="sm" variant="secondary" aria-label={`Solicitar reapertura de ${p.name}`} onClick={() => setReopening(p)}>
                            <RotateCcw className="size-3" aria-hidden />
                            Solicitar reapertura
                          </Button>
                        ) : (
                          <span className="text-[11.5px] text-muted">Ejercicio cerrado</span>
                        ),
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

      {pending.length > 0 && (
        <Card title="Solicitudes de reapertura pendientes" description="Las aprueba o rechaza un administrador distinto de quien las pidió.">
          <ul className="grid divide-y divide-line">
            {pending.map((r) => {
              const requester = actorLabel(r.requestedBy, currentUser)
              const own = r.requestedBy === currentUser
              return (
                <li key={r.publicId} className="flex flex-wrap items-center gap-3 py-2.5 text-[12.5px]">
                  <span className="tabular-nums text-muted">{formatDate(r.requestedAt.slice(0, 10))}</span>
                  <span className="min-w-0 flex-1 text-text">
                    Pedida por {requester}
                    {(() => { const p = periods.find((x) => x.publicId === r.accountingPeriodPublicId); return p ? ` · Período ${p.name}` : '' })()}
                    {r.reason ? ` · Motivo: ${r.reason}` : ' · Sin motivo registrado'}
                  </span>
                  {admin && !own && (
                    <span className="flex gap-2">
                      <Button size="sm" variant="secondary" onClick={() => setResolving({ request: r, approve: false })}>
                        Rechazar
                      </Button>
                      <Button size="sm" variant="primary" onClick={() => setResolving({ request: r, approve: true })}>
                        Aprobar
                      </Button>
                    </span>
                  )}
                  {own && <span className="text-muted">Tu solicitud: la resuelve otro administrador.</span>}
                </li>
              )
            })}
          </ul>
        </Card>
      )}

      {closings.length > 0 && (
        <DataPanel>
          <Table
            columns={[
              { key: 'year', header: 'Ejercicio', render: (c) => <span className="font-medium">Ejercicio {c.year}</span> },
              { key: 'account', header: 'Utilidad acumulada', render: (c) => <span className="font-mono tabular-nums">{c.retainedEarningsAccountCode}</span> },
              { key: 'entries', header: terms.closingEntries, align: 'right', render: (c) => <span className="tabular-nums">{c.journalEntryPublicIds.length}</span> },
              { key: 'closedAt', header: 'Cerrado el', render: (c) => <span className="tabular-nums">{formatDate(c.closedAt.slice(0, 10))}</span> },
            ]}
            rows={closings}
            rowKey={(c) => c.publicId}
          />
        </DataPanel>
      )}

      {reopening && (
        <RequestReopenDialog
          period={reopening}
          onClose={() => setReopening(null)}
          onRequested={() => {
            setReopening(null)
            reloadReopenRequests()
          }}
        />
      )}

      {resolving && (
        <ResolveReopenDialog
          request={resolving.request}
          approve={resolving.approve}
          requesterLabel={actorLabel(resolving.request.requestedBy, currentUser)}
          onClose={() => setResolving(null)}
          onResolved={() => {
            setResolving(null)
            reloadReopenRequests()
            reload()
          }}
        />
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
