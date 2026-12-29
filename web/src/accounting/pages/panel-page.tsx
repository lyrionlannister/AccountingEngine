import { Bell, CalendarClock, CheckCircle2, ChevronRight, ListTree, Plus, RefreshCw, Scale } from 'lucide-react'
import { Link } from 'react-router'
import { useAuth } from '../../auth/hooks/use-auth'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { canPostEntries } from '../../companies/utils/role-permissions'
import { Card } from '../../layout/components/card'
import { PageTitle } from '../../layout/components/page-title'
import { QueryBoundary } from '../../layout/components/query-boundary'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import { ApiError } from '../../lib/http'
import { Badge } from '../../ui/components/badge'
import { Button } from '../../ui/components/button'
import { BUTTON_BASE, BUTTON_SIZE_CLASSES, BUTTON_VARIANT_CLASSES } from '../../ui/constants/button-styles'
import type { BadgeTone } from '../../ui/types/badge'
import { KpiCard } from '../components/kpi-card'
import { MonthlyFlowChart } from '../components/monthly-flow-chart'
import type { DashboardTaskSeverity, DashboardToday } from '../types/dashboard'
import { formatDate, formatDateTime, formatTime, toCents } from '../utils/formatters'

const SEVERITY_BADGES: Record<DashboardTaskSeverity, { tone: BadgeTone; label: string }> = {
  high: { tone: 'error', label: 'Urgente' },
  medium: { tone: 'warning', label: 'Atención' },
  low: { tone: 'neutral', label: 'Aviso' },
}

const periodDescription = (data: DashboardToday): string => {
  if (!data.currentPeriod) return 'Sin período abierto: crea uno para registrar comprobantes'
  const { name, daysToClose } = data.currentPeriod
  if (daysToClose < 0) return `${name} · venció hace ${-daysToClose} ${-daysToClose === 1 ? 'día' : 'días'} y sigue abierto`
  if (daysToClose === 0) return `${name} · termina hoy`
  return `${name} · cierra en ${daysToClose} ${daysToClose === 1 ? 'día' : 'días'}`
}

/**
 * Panel del día orientado a tareas: una sola llamada a /dashboard/today trae período abierto, saldos héroe,
 * tareas derivadas de pendientes reales, recordatorios próximos, avisos y la serie mensual ingresos/gastos.
 * El front ya no compone el panel con la balanza ni lista comprobantes recientes.
 */
export const PanelPage = () => {
  const { activeCompany } = useAuth()
  const { company, terms } = useActiveCompany()
  const countryCode = company?.countryCode
  const dashboard = useApiQuery<DashboardToday>('/dashboard/today')
  // Una respuesta que no trae la forma del panel no debe tumbar la pantalla: se trata como error de lectura.
  const raw = dashboard.data
  const data = raw && typeof raw.date === 'string' && raw.balances && Array.isArray(raw.tasks) ? raw : null
  const malformed = raw !== null && data === null

  const quickLink = `${BUTTON_BASE} ${BUTTON_VARIANT_CLASSES.secondary} ${BUTTON_SIZE_CLASSES.md} no-underline`

  return (
    <div className="grid content-start gap-5">
      <PageTitle
        section="Inicio"
        title="Panel del día"
        description={data ? `${formatDate(data.date, countryCode)} · ${periodDescription(data)}` : 'Tareas, saldos y avisos de hoy'}
        actions={
          <>
            {dashboard.loadedAt !== null && (
              <span className="flex items-center gap-2 text-[11.5px] text-muted">
                <span>Datos descargados a las {formatTime(dashboard.loadedAt, countryCode)}</span>
                <Button size="md" variant="ghost" onClick={dashboard.reload} loading={dashboard.loading} aria-label="Actualizar panel">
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

      <QueryBoundary
        loading={dashboard.loading && !data}
        error={dashboard.error ?? (malformed ? new ApiError(0, 'El servidor devolvió un panel incompleto. Intenta actualizar.') : null)}
        onRetry={dashboard.reload}
      >
        {data && (
          <>
            <section aria-label={`Saldos en ${data.currencyCode}`} className="grid grid-cols-1 gap-3 sm:grid-cols-2 xl:grid-cols-3">
              <KpiCard label={`Disponible · caja y bancos (${data.currencyCode})`} cents={toCents(data.balances.cashAndBanks)} testId="hero-cash-and-banks" countryCode={countryCode} />
              <KpiCard label={`Cuentas por cobrar (${data.currencyCode})`} cents={toCents(data.balances.accountsReceivable)} testId="hero-receivable" countryCode={countryCode} />
              <KpiCard label={`Cuentas por pagar (${data.currencyCode})`} cents={toCents(data.balances.accountsPayable)} testId="hero-payable" countryCode={countryCode} />
              <KpiCard label="Ingresos del mes" cents={toCents(data.balances.revenueThisMonth)} testId="kpi-revenue" countryCode={countryCode} />
              <KpiCard label="Gastos del mes" cents={toCents(data.balances.expensesThisMonth)} testId="kpi-expense" countryCode={countryCode} />
              <KpiCard label="Resultado del mes" cents={toCents(data.balances.resultThisMonth)} testId="kpi-profit" countryCode={countryCode} />
            </section>

            <div className="grid items-start gap-5 lg:grid-cols-3">
              <div className="grid gap-5 lg:col-span-2">
                <Card
                  title="Tareas de hoy"
                  description={data.tasks.length === 0 ? 'Derivadas de los pendientes reales de la empresa.' : `${data.tasks.length} ${data.tasks.length === 1 ? 'pendiente' : 'pendientes'} por resolver`}
                >
                  {data.tasks.length === 0 ? (
                    <p className="flex items-center gap-2 text-[12.5px] text-muted">
                      <CheckCircle2 className="size-4 shrink-0 text-success-text" aria-hidden />
                      Nada pendiente: sin borradores, facturas rechazadas ni cierres vencidos.
                    </p>
                  ) : (
                    <ul className="grid divide-y divide-line">
                      {data.tasks.map((task) => (
                        <li key={task.kind}>
                          <Link to={task.link} className="flex items-center gap-3 py-2.5 text-[12.5px] text-text no-underline hover:bg-row-hover">
                            <Badge tone={SEVERITY_BADGES[task.severity].tone}>{SEVERITY_BADGES[task.severity].label}</Badge>
                            <span className="min-w-0 flex-1">
                              <span className="block font-medium">{task.title}</span>
                              <span className="block text-muted">{task.detail}</span>
                            </span>
                            {task.count > 1 && (
                              <span className="shrink-0 rounded-full bg-bg px-2 py-0.5 font-mono text-[11.5px] tabular-nums text-muted">{task.count}</span>
                            )}
                            <ChevronRight className="size-4 shrink-0 text-muted" aria-hidden />
                          </Link>
                        </li>
                      ))}
                    </ul>
                  )}
                </Card>

                <Card title="Ingresos contra gastos" description={`Últimos ${data.monthlyFlow.length} meses · ${data.currencyCode}`}>
                  <MonthlyFlowChart months={data.monthlyFlow} currencyCode={data.currencyCode} countryCode={countryCode} />
                </Card>
              </div>

              <div className="grid gap-5">
                <Card title="Recordatorios próximos" description="Los tuyos en esta empresa, por vencimiento.">
                  {data.upcomingReminders.length === 0 ? (
                    <p className="text-[12.5px] text-muted">
                      No tienes recordatorios próximos.{' '}
                      <Link to="/recordatorios" className="text-link">Crear uno</Link>
                    </p>
                  ) : (
                    <ul className="grid divide-y divide-line">
                      {data.upcomingReminders.map((reminder) => (
                        <li key={reminder.publicId} className="flex items-center gap-3 py-2.5 text-[12.5px]">
                          <CalendarClock className="size-3.5 shrink-0 text-muted" aria-hidden />
                          <span className="min-w-0 flex-1">
                            <span className="block truncate font-medium text-text">{reminder.title}</span>
                            <span className="block text-muted">{formatDateTime(reminder.dueAtUtc, countryCode)}</span>
                          </span>
                          {reminder.urgent && <Badge tone="error">Urgente</Badge>}
                        </li>
                      ))}
                    </ul>
                  )}
                </Card>

                <Card
                  title="Avisos"
                  description={data.unreadNotifications > 0 ? `${data.unreadNotifications} sin leer` : 'Sin avisos sin leer.'}
                >
                  {data.notices.length === 0 ? (
                    <p className="text-[12.5px] text-muted">Todavía no hay avisos para ti en esta empresa.</p>
                  ) : (
                    <ul className="grid divide-y divide-line">
                      {data.notices.map((notice) => {
                        const content = (
                          <>
                            <Bell className={`size-3.5 shrink-0 ${notice.isRead ? 'text-muted' : 'text-primary'}`} aria-hidden />
                            <span className="min-w-0 flex-1">
                              <span className={`block truncate ${notice.isRead ? 'text-muted' : 'font-medium text-text'}`}>{notice.title}</span>
                              {notice.body && <span className="block truncate text-muted">{notice.body}</span>}
                              <span className="block text-muted">{formatDateTime(notice.createdAt, countryCode)}</span>
                            </span>
                            {!notice.isRead && <span className="size-2 shrink-0 rounded-full bg-primary" aria-label="Sin leer" />}
                          </>
                        )
                        return (
                          <li key={notice.publicId}>
                            {notice.link ? (
                              <Link to={notice.link} className="flex items-center gap-3 py-2.5 text-[12.5px] text-text no-underline hover:bg-row-hover">
                                {content}
                              </Link>
                            ) : (
                              <span className="flex items-center gap-3 py-2.5 text-[12.5px]">{content}</span>
                            )}
                          </li>
                        )
                      })}
                    </ul>
                  )}
                </Card>
              </div>
            </div>
          </>
        )}
      </QueryBoundary>
    </div>
  )
}
