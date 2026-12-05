import { BookText, ListTree, Plus, Scale } from 'lucide-react'
import { Link } from 'react-router'
import { useAuth } from '../../auth/hooks/use-auth'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { canPostEntries } from '../../companies/utils/role-permissions'
import { Card } from '../../layout/components/card'
import { PageTitle } from '../../layout/components/page-title'
import { QueryBoundary } from '../../layout/components/query-boundary'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import type { PagedResult } from '../../lib/types/paged-result'
import { buildPath } from '../../lib/utils/build-path'
import { Alert } from '../../ui/components/alert'
import { Badge } from '../../ui/components/badge'
import { BUTTON_BASE, BUTTON_SIZE_CLASSES, BUTTON_VARIANT_CLASSES } from '../../ui/constants/button-styles'
import { KpiCard } from '../components/kpi-card'
import { JOURNAL_ENTRY_STATUS_LABELS, JOURNAL_ENTRY_STATUS_TONES } from '../constants/journal-entry-labels'
import { RECENT_ENTRIES_COUNT, TRIAL_BALANCE_PAGE_SIZE } from '../constants/page-sizes'
import { useCurrentPeriod } from '../hooks/use-current-period'
import type { JournalEntryListItem } from '../types/journal-entry'
import type { TrialBalanceResult } from '../types/trial-balance'
import { formatDate } from '../utils/formatters'
import { incomeKpis } from '../utils/income-kpis'

export const PanelPage = () => {
  const { activeCompany } = useAuth()
  const { terms } = useActiveCompany()
  const { current } = useCurrentPeriod()
  const period = current?.publicId

  const balance = useApiQuery<TrialBalanceResult>(
    period ? buildPath('/trial-balance', { period, page: 1, pageSize: TRIAL_BALANCE_PAGE_SIZE }) : null,
  )
  const recent = useApiQuery<PagedResult<JournalEntryListItem>>(
    period ? buildPath('/journal-entries', { page: 1, pageSize: RECENT_ENTRIES_COUNT, period }) : null,
  )

  const quickLink = `${BUTTON_BASE} ${BUTTON_VARIANT_CLASSES.secondary} ${BUTTON_SIZE_CLASSES.md} no-underline`
  const kpis = balance.data && balance.data.totalPages <= 1 ? incomeKpis(balance.data.items) : null

  return (
    <div className="grid content-start gap-5">
      <PageTitle
        section="General"
        title="Panel financiero"
        description={current ? `${current.name} · ingresos, gastos y ${terms.entries.toLowerCase()} recientes` : 'Sin períodos contables'}
        actions={
          <>
            {canPostEntries(activeCompany) && (
              <Link to="/polizas/nueva" className={quickLink}>
                <Plus className="size-3.5" aria-hidden />
                {terms.newEntry}
              </Link>
            )}
            <Link to="/balanza" className={quickLink}>
              <Scale className="size-3.5" aria-hidden />
              Balanza
            </Link>
            <Link to="/cuentas" className={quickLink}>
              <ListTree className="size-3.5" aria-hidden />
              Cuentas
            </Link>
          </>
        }
      />

      {!current && <Alert tone="info">Crea un período contable para empezar a registrar {terms.entries.toLowerCase()}.</Alert>}

      {current && (
        <QueryBoundary loading={balance.loading && !balance.data} error={balance.error} onRetry={balance.reload}>
          {kpis ? (
            <div className="grid grid-cols-1 gap-3 md:grid-cols-3">
              <KpiCard label="Ingresos del período" cents={kpis.revenueCents} testId="kpi-revenue" />
              <KpiCard label="Gastos del período" cents={kpis.expenseCents} testId="kpi-expense" />
              <KpiCard label="Utilidad del período" cents={kpis.profitCents} testId="kpi-profit" />
            </div>
          ) : (
            balance.data && (
              <Alert tone="info">
                La empresa tiene más de 100 cuentas: el panel no calcula los indicadores para no mostrar cifras parciales.
                Consulta la balanza.
              </Alert>
            )
          )}
        </QueryBoundary>
      )}

      {current && (
        <Card title={`${terms.entries} recientes`} description="Movimientos según el último recálculo de saldos.">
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
                      <Badge tone={JOURNAL_ENTRY_STATUS_TONES[e.status]}>{JOURNAL_ENTRY_STATUS_LABELS[e.status]}</Badge>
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
