import { PageTitle } from '../../layout/components/page-title'
import { DataPanel } from '../../layout/components/data-panel'
import { Badge } from '../../ui/components/badge'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import type { BillingOverview } from '../types/billing'
import { formatBillingDate, formatCop, subscriptionStatusLabel } from '../utils/billing-format'

/**
 * Suscripción solo informativa: plan, estado, próximo cobro y método registrado.
 * Aquí no se cobra ni se captura tarjeta: los cobros los hace el servicio de
 * pagos de Innoval, fuera de EsQuadra.
 */
export const SubscriptionPage = () => {
  const { data, error, loading } = useApiQuery<BillingOverview>('/billing/overview')
  const subscription = data?.subscription ?? null
  const currentPlan = data?.plans.find((plan) => plan.key === subscription?.planKey)

  return (
    <div className="grid content-start gap-5">
      <PageTitle
        section="Cuenta"
        title="Suscripción"
        description="Tu plan de EsQuadra en pesos colombianos. Los cobros los realiza el servicio de pagos de Innoval; en esta pantalla no se paga ni se registra tarjeta."
      />
      {loading && <p>Cargando suscripción…</p>}
      {error && <p role="alert">{error.message}</p>}
      {data && (
        <>
          <DataPanel>
            <div className="grid gap-3 px-4.5 py-3.5 text-sm">
              {subscription ? (
                <>
                  <div className="flex flex-wrap items-center gap-2">
                    <strong className="font-head text-base">Plan {subscription.planName}</strong>
                    <Badge tone={subscription.status === 'Active' || subscription.status === 'Trial' ? 'success' : 'warning'}>
                      {subscriptionStatusLabel(subscription.status)}
                    </Badge>
                    {subscription.cancelAtPeriodEnd && <Badge tone="neutral">Cancela al fin del periodo</Badge>}
                  </div>
                  <dl className="grid gap-2 sm:grid-cols-2">
                    <div className="grid gap-0.5">
                      <dt className="font-mono text-[10.5px] tracking-wider text-muted uppercase">Precio</dt>
                      <dd className="font-mono tabular-nums">{formatCop(subscription.price)} / mes</dd>
                    </div>
                    <div className="grid gap-0.5">
                      <dt className="font-mono text-[10.5px] tracking-wider text-muted uppercase">Próximo cobro</dt>
                      <dd>{subscription.nextChargeAt ? formatBillingDate(subscription.nextChargeAt) : 'Sin cobro programado'}</dd>
                    </div>
                    {subscription.trialEndsAt && (
                      <div className="grid gap-0.5">
                        <dt className="font-mono text-[10.5px] tracking-wider text-muted uppercase">Prueba gratuita hasta</dt>
                        <dd>{formatBillingDate(subscription.trialEndsAt)}</dd>
                      </div>
                    )}
                    {subscription.currentPeriodEnd && (
                      <div className="grid gap-0.5">
                        <dt className="font-mono text-[10.5px] tracking-wider text-muted uppercase">Periodo vigente hasta</dt>
                        <dd>{formatBillingDate(subscription.currentPeriodEnd)}</dd>
                      </div>
                    )}
                    <div className="grid gap-0.5">
                      <dt className="font-mono text-[10.5px] tracking-wider text-muted uppercase">Método de pago</dt>
                      <dd>
                        {subscription.cardLastFour
                          ? `${subscription.cardBrand ?? 'Tarjeta'} terminada en ${subscription.cardLastFour}${
                              subscription.cardExpMonth ? ` · vence ${subscription.cardExpMonth}/${subscription.cardExpYear}` : ''
                            }`
                          : 'Sin método registrado en el servicio de pagos de Innoval'}
                      </dd>
                    </div>
                  </dl>
                </>
              ) : (
                <p>
                  Aún no tienes suscripción activa. El alta y el cobro se hacen desde el servicio de pagos de Innoval,
                  no desde EsQuadra.
                </p>
              )}
            </div>
          </DataPanel>

          <DataPanel>
            <div className="grid gap-4 px-4.5 py-3.5">
              <h2 className="font-head text-base font-semibold text-text">Planes</h2>
              <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
                {data.plans.map((plan) => (
                  <article
                    key={plan.key}
                    aria-current={currentPlan?.key === plan.key ? 'true' : undefined}
                    className={`grid content-start gap-1 rounded-md border bg-surface p-4 text-sm ${
                      currentPlan?.key === plan.key ? 'border-primary shadow-card' : 'border-line'
                    }`}
                  >
                    <span className="flex items-center gap-2">
                      <strong>{plan.name}</strong>
                      {currentPlan?.key === plan.key && <Badge tone="success">Tu plan</Badge>}
                    </span>
                    <span className="font-mono tabular-nums">{formatCop(plan.price)} / mes</span>
                    <span className="text-muted">
                      {plan.maxCompanies} empresa(s) · {plan.maxUsers} usuarios
                    </span>
                    <span className="text-muted">{plan.trialDays} días de prueba gratuita</span>
                  </article>
                ))}
              </div>
              <p className="text-sm text-muted">
                Para cambiar de plan o actualizar el método de pago, usa el servicio de pagos de Innoval.
              </p>
            </div>
          </DataPanel>
        </>
      )}
    </div>
  )
}
