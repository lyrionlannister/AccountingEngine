import { BookText, ListTree, Plus, RefreshCw, Scale } from 'lucide-react'
import { Link } from 'react-router'
import { useAuth } from '../../auth/hooks/use-auth'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { canPostEntries } from '../../companies/utils/role-permissions'
import { Card } from '../../layout/components/card'
import { PageTitle } from '../../layout/components/page-title'
import { QueryBoundary } from '../../layout/components/query-boundary'
import { useApiCatalog } from '../../lib/hooks/use-api-catalog'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import { Button } from '../../ui/components/button'
import type { PagedResult } from '../../lib/types/paged-result'
import { buildPath } from '../../lib/utils/build-path'
import { Alert } from '../../ui/components/alert'
import { Badge } from '../../ui/components/badge'
import { BUTTON_BASE, BUTTON_SIZE_CLASSES, BUTTON_VARIANT_CLASSES } from '../../ui/constants/button-styles'
import { KpiCard } from '../components/kpi-card'
import { journalEntryStatusLabels, JOURNAL_ENTRY_STATUS_TONES } from '../constants/journal-entry-labels'
import { RECENT_ENTRIES_COUNT } from '../constants/page-sizes'
import { useCurrentPeriod } from '../hooks/use-current-period'
import type { JournalEntryListItem } from '../types/journal-entry'
import type { TrialBalanceLine } from '../types/trial-balance'
import { formatDate, formatDateTime, formatTime } from '../utils/formatters'
import { incomeKpis } from '../utils/income-kpis'

export const PanelPage = () => {
  const { activeCompany } = useAuth()
  const { company, terms } = useActiveCompany()
  const { current } = useCurrentPeriod()
  const period = current?.publicId

  // La balanza completa (todas las páginas): con más de 100 cuentas los indicadores no pueden salir de una sola.
  const balance = useApiCatalog<TrialBalanceLine>(period ? '/trial-balance' : null, { period })
  const recent = useApiQuery<PagedResult<JournalEntryListItem>>(
    period ? buildPath('/journal-entries', { page: 1, pageSize: RECENT_ENTRIES_COUNT, period }) : null,
  )

  const quickLink = `${BUTTON_BASE} ${BUTTON_VARIANT_CLASSES.secondary} ${BUTTON_SIZE_CLASSES.md} no-underline`
  const kpis = balance.loadedAt !== null && !balance.error ? incomeKpis(balance.items) : null
  const pendingRecalculation = balance.items.some((l) => l.calculatedAt === null && (l.type === 'Revenue' || l.type === 'Expense'))
  const refreshing = balance.loading || recent.loading
  const refresh = () => {
    balance.reload()
    recent.reload()
  }
  const loadedAt = [balance.loadedAt, recent.loadedAt].filter((t): t is number => t !== null)
  const updatedAt = loadedAt.length === 2 ? Math.min(...loadedAt) : null
  const balancesCalculatedAt = balance.items.map((l) => l.calculatedAt).filter(Boolean).sort()[0]

  return (
    <div className="grid content-start gap-5">
      <PageTitle
        section="General"
        title="Panel financiero"
        description={current ? `${current.name} · ingresos, gastos y ${terms.entries.toLowerCase()} recientes` : 'Sin períodos contables'}
        actions={
          <>
            {current && (
              <span className="flex items-center gap-2 text-[11.5px] text-muted">
                {balancesCalculatedAt ? <span>Saldos calculados el {formatDateTime(balancesCalculatedAt, company?.countryCode)}</span> : updatedAt !== null && <span>Datos descargados a las {formatTime(updatedAt, company?.countryCode)}; saldos sin calcular</span>}
                <Button size="md" variant="ghost" onClick={refresh} loading={refreshing} aria-label="Actualizar panel">
                  <RefreshCw className="size-3.5" aria-hidden />
                  Actualizar
                </Button>
              </span>
            )}
            {canPostEntries(activeCompany) && (
              <Link to="/polizas/nueva" className={quickLink}>
                <Plus className="size-3.5" aria-hidden />
                {terms.newEntry}
              </Link>
            )}
            <Link to="/balanza" className={quickLink}>
              <Scale className="size-3.5" aria-hidden />
              {terms.trialBalanceShort}
            </Link>
            <Link to="/cuentas" className={quickLink}>
              <ListTree className="size-3.5" aria-hidden />
              {terms.accountsNav}
            </Link>
          </>
        }
      />

      {!current && (
        <Alert tone="info" action={<Link to="/periodos" className={quickLink}>Ir a períodos</Link>}>
          Crea un período contable para empezar a registrar {terms.entries.toLowerCase()}.
        </Alert>
      )}

      {current && (
        <QueryBoundary loading={balance.loading && balance.loadedAt === null} error={balance.error} onRetry={balance.reload}>
          {kpis && (
            <div className="grid gap-3">
              <div className="grid grid-cols-1 gap-3 md:grid-cols-3">
                <KpiCard label="Ingresos del período" cents={kpis.revenueCents} testId="kpi-revenue" />
                <KpiCard label="Gastos del período" cents={kpis.expenseCents} testId="kpi-expense" />
                <KpiCard label="Utilidad del período" cents={kpis.profitCents} testId="kpi-profit" />
              </div>
              <div className="grid gap-1.5" aria-label="Ingresos contra gastos del período">
                {([['Ingresos', kpis.revenueCents], ['Gastos', kpis.expenseCents]] as const).map(([label, cents]) => (
                  <div key={label} className="flex items-center gap-2 text-[11.5px] text-muted">
                    <span className="w-16">{label}</span>
                    <div className="h-2.5 flex-1 rounded bg-bg">
                      <div className="h-2.5 rounded bg-accent" style={{ width: `${Math.min(100, Math.abs(cents) / Math.max(1, Math.abs(kpis.revenueCents), Math.abs(kpis.expenseCents)) * 100)}%` }} />
                    </div>
                  </div>
                ))}
              </div>
              {pendingRecalculation && (
                <Alert tone="warning">
                  Algunas cuentas de ingresos o gastos todavía no tienen su saldo calculado en este período: sus
                  movimientos aparecen en cero. Consulta {terms.trialBalanceShort.toLowerCase()}.
                </Alert>
              )}
            </div>
          )}
        </QueryBoundary>
      )}

      {current && (
        <Card title={`${terms.entries} recientes`} description={terms.recentEntriesDescription}>
          <QueryBoundary loading={recent.loading && !recent.data} error={recent.error} onRetry={recent.reload}>
            {(recent.data?.items ?? []).length === 0 ? (
              <p className="text-[12.5px] text-muted">Todavía no hay {terms.entries.toLowerCase()} en este período.</p>
            ) : (
              <ul className="grid divide-y divide-line">
                {(recent.data?.items ?? []).map((e) => (
                  <li key={e.publicId}>
                    <Link to={`/polizas/${e.publicId}`} className="flex items-center gap-3 py-2.5 text-[12.5px] text-text no-underline hover:bg-row-hover">
                      <BookText className="size-3.5 shrink-0 text-muted" aria-hidden />
                      <span className="w-24 shrink-0 tabular-nums text-muted">{formatDate(e.entryDate)}</span>
                      <span className="w-20 shrink-0 font-mono">
                        {e.voucherTypeCode} {e.sequenceNumber ?? ''}
                      </span>
                      <span className="min-w-0 flex-1 truncate">{e.description}</span>
                      <Badge tone={JOURNAL_ENTRY_STATUS_TONES[e.status]}>{journalEntryStatusLabels(terms)[e.status]}</Badge>
                    </Link>
                  </li>
                ))}
              </ul>
            )}
          </QueryBoundary>
        </Card>
      )}
    </div>
  )
}
