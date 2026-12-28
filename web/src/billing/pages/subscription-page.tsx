import { useEffect, useState } from 'react'
import { PageTitle } from '../../layout/components/page-title'
import { DataPanel } from '../../layout/components/data-panel'
import { Button } from '../../ui/components/button'
import { Checkbox } from '../../ui/components/checkbox'
import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { useAuth } from '../../auth/hooks/use-auth'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import { ApiError, getJson, postJson } from '../../lib/http'
import { ConfirmChargeDialog } from '../components/confirm-charge-dialog'
import { ThreeDsFrame } from '../components/three-ds-frame'
import type { BillingOverview, CheckoutConfig, CheckoutResult } from '../types/billing'
import {
  decodeThreeDsHtml,
  formatBillingDate,
  formatCop,
  subscriptionStatusLabel,
  wompiBaseUrl,
} from '../utils/billing-format'

/**
 * Suscripción comercial. Colombia cobra con Wompi: la tarjeta se tokeniza en el navegador directo
 * contra Wompi (nunca pasa por nuestro servidor) y el challenge 3DS se renderiza en iframe con polling.
 * México aún no tiene pasarela: se muestra el aviso y no se ofrece checkout.
 */
export const SubscriptionPage = () => {
  const { company } = useActiveCompany()
  const { activeCompany } = useAuth()
  const { data, error, loading, reload } = useApiQuery<BillingOverview>('/billing/overview')
  const [planKey, setPlanKey] = useState<string>('')
  const [email, setEmail] = useState('')
  const [cardNumber, setCardNumber] = useState('')
  const [cardHolder, setCardHolder] = useState('')
  const [expMonth, setExpMonth] = useState('')
  const [expYear, setExpYear] = useState('')
  const [cvc, setCvc] = useState('')
  const [acceptedTerms, setAcceptedTerms] = useState(false)
  const [acceptedData, setAcceptedData] = useState(false)
  const [config, setConfig] = useState<CheckoutConfig | null>(null)
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState<string | null>(null)
  const [formError, setFormError] = useState<string | null>(null)
  const [threeDsHtml, setThreeDsHtml] = useState<string | null>(null)
  const [polling, setPolling] = useState(false)
  const [confirmingCharge, setConfirmingCharge] = useState(false)

  const isColombia = company?.countryCode === 'CO'
  const subscription = data?.subscription ?? null
  const selectedPlan = data?.plans.find((p) => p.key === (planKey || subscription?.planKey)) ?? data?.plans[0]

  useEffect(() => {
    if (!isColombia || !activeCompany) return
    getJson<CheckoutConfig>(`/companies/${activeCompany.companyPublicId}/billing/checkout-config`)
      .then(setConfig)
      .catch((err: unknown) => setFormError(err instanceof ApiError ? err.message : 'No se pudo cargar la pasarela de pago.'))
  }, [isColombia, activeCompany])

  useEffect(() => {
    if (!polling || !activeCompany) return
    const timer = window.setInterval(async () => {
      try {
        const result = await postJson<CheckoutResult>(
          `/companies/${activeCompany.companyPublicId}/billing/payment-method/refresh`)
        if (result.paymentSourceStatus !== 'PENDING') {
          setPolling(false)
          setThreeDsHtml(null)
          setMessage(result.message ?? 'Método de pago actualizado.')
          reload()
        } else if (result.threeDsHtml) {
          setThreeDsHtml(decodeThreeDsHtml(result.threeDsHtml))
        }
      } catch {
        setPolling(false)
        setFormError('No se pudo confirmar el método de pago. Recarga la página para ver su estado antes de registrarlo de nuevo.')
      }
    }, 3000)
    return () => window.clearInterval(timer)
  }, [polling, activeCompany, reload])

  const checkout = async () => {
    if (!activeCompany || !config || !selectedPlan) return
    setBusy(true)
    setFormError(null)
    setMessage(null)
    try {
      const tokenResponse = await fetch(`${wompiBaseUrl(config.environment)}/tokens/cards`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${config.publicKey}` },
        body: JSON.stringify({
          number: cardNumber.replace(/\s/g, ''),
          cvc,
          exp_month: expMonth.padStart(2, '0'),
          exp_year: expYear.slice(-2),
          card_holder: cardHolder,
        }),
      })
      const tokenJson = (await tokenResponse.json().catch(() => null)) as { data?: { id?: string } } | null
      const cardToken = tokenJson?.data?.id
      if (!tokenResponse.ok || !cardToken) throw new Error('Wompi no aceptó la tarjeta; revisa los datos e intenta de nuevo.')
      const result = await postJson<CheckoutResult>(
        `/companies/${activeCompany.companyPublicId}/billing/checkout`,
        {
          planKey: selectedPlan.key,
          customerEmail: email,
          cardToken,
          acceptanceToken: config.acceptanceToken,
          personalAuthToken: config.personalAuthToken,
        },
      )
      setCardNumber('')
      setCvc('')
      setMessage(result.message)
      if (result.paymentSourceStatus === 'PENDING') {
        if (result.threeDsHtml) setThreeDsHtml(decodeThreeDsHtml(result.threeDsHtml))
        setPolling(true)
      }
      reload()
    } catch (err) {
      setFormError(err instanceof Error ? err.message : 'No se pudo completar el registro del método de pago.')
    } finally {
      setBusy(false)
    }
  }

  const act = async (action: 'charge-now' | 'cancel') => {
    if (!activeCompany) return
    setBusy(true)
    setFormError(null)
    try {
      await postJson(
        `/companies/${activeCompany.companyPublicId}/billing/${action}`,
        action === 'cancel' ? { atPeriodEnd: true } : undefined,
      )
      setMessage(action === 'cancel' ? 'Cancelación programada al fin del periodo.' : 'Cobro intentado; revisa el estado.')
      reload()
    } catch (err) {
      setFormError(err instanceof ApiError ? err.message : 'No se pudo completar la acción.')
    } finally {
      setBusy(false)
      setConfirmingCharge(false)
    }
  }

  return (
    <div className="grid content-start gap-5">
      <PageTitle
        section="Cuenta"
        title="Suscripción"
        description={isColombia
          ? 'Plan de EsQuadra para tu empresa, cobrado en pesos colombianos con Wompi.'
          : 'La suscripción en línea para empresas de México aún no está disponible.'}
      />
      {loading && <p>Cargando suscripción…</p>}
      {error && <p role="alert">{error.message}</p>}
      {data && !data.gatewayAvailable && (
        <DataPanel>
          <p className="px-4.5 py-3.5 text-sm">
            Todavía no hay pasarela de pago configurada para empresas de {data.countryCode}.
            Tu contabilidad sigue funcionando; el cobro en línea se habilitará cuando la pasarela de tu país esté lista.
          </p>
        </DataPanel>
      )}
      {data?.gatewayAvailable && (
        <>
          <DataPanel>
            <div className="grid gap-2 px-4.5 py-3.5 text-sm">
              {subscription ? (
                <>
                  <p><strong>Plan {subscription.planName}</strong> · {formatCop(subscription.price)} / mes</p>
                  <p>Estado: {subscriptionStatusLabel(subscription.status)}
                    {subscription.cancelAtPeriodEnd ? ' (cancela al fin del periodo)' : ''}</p>
                  {subscription.trialEndsAt && <p>Prueba gratuita hasta: {formatBillingDate(subscription.trialEndsAt)}</p>}
                  {subscription.currentPeriodEnd && <p>Periodo vigente hasta: {formatBillingDate(subscription.currentPeriodEnd)}</p>}
                  {subscription.nextChargeAt && <p>Próximo cobro: {formatBillingDate(subscription.nextChargeAt)}</p>}
                  {subscription.cardLastFour && (
                    <p>Método de pago: {subscription.cardBrand ?? 'Tarjeta'} terminada en {subscription.cardLastFour}
                      {subscription.cardExpMonth ? ` · vence ${subscription.cardExpMonth}/${subscription.cardExpYear}` : ''}</p>
                  )}
                  <div className="flex flex-wrap gap-2 pt-1">
                    {subscription.chargeDue && subscription.status !== 'Cancelled' && (
                      <Button loading={busy} onClick={() => setConfirmingCharge(true)}>Cobrar ahora</Button>
                    )}
                    {subscription.status !== 'Cancelled' && !subscription.cancelAtPeriodEnd && (
                      <Button loading={busy} onClick={() => act('cancel')}>Cancelar al fin del periodo</Button>
                    )}
                  </div>
                </>
              ) : (
                <p>Aún no tienes suscripción. Elige un plan y registra tu tarjeta para empezar la prueba gratuita.</p>
              )}
              {message && <p role="status">{message}</p>}
              {formError && <p role="alert">{formError}</p>}
            </div>
          </DataPanel>

          <DataPanel>
            <div className="grid gap-4 px-4.5 py-3.5">
              <h2 className="font-head text-base font-semibold text-text">Planes</h2>
              <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3" role="radiogroup" aria-label="Planes disponibles">
                {data.plans.map((plan) => (
                  <label key={plan.key} className="grid cursor-pointer gap-1 rounded-md border border-line bg-surface p-4 text-sm has-[:checked]:border-primary">
                    <span className="flex items-center gap-2">
                      <input
                        type="radio"
                        name="plan"
                        value={plan.key}
                        checked={selectedPlan?.key === plan.key}
                        onChange={() => setPlanKey(plan.key)}
                        className="size-4 accent-primary"
                      />
                      <strong>{plan.name}</strong>
                    </span>
                    <span>{formatCop(plan.price)} / mes</span>
                    <span>{plan.maxCompanies} empresa(s) · {plan.maxUsers} usuarios</span>
                    <span>{plan.trialDays} días de prueba gratuita</span>
                  </label>
                ))}
              </div>

              <h2 className="font-head text-base font-semibold text-text">Método de pago</h2>
              <p className="text-sm text-muted">
                Los datos de la tarjeta van directo a Wompi; EsQuadra solo guarda la marca y los últimos 4 dígitos.
                {config?.environment === 'sandbox' ? ' Ambiente de pruebas (sandbox): usa tarjetas de prueba, no reales.' : ''}
              </p>
              <div className="grid gap-3 sm:grid-cols-2">
                <Field id="billing-email" label="Correo del pagador">
                  <Input id="billing-email" type="email" autoComplete="email" value={email}
                    onChange={(e) => setEmail(e.target.value)} required />
                </Field>
                <Field id="billing-holder" label="Nombre en la tarjeta">
                  <Input id="billing-holder" autoComplete="cc-name" value={cardHolder}
                    onChange={(e) => setCardHolder(e.target.value)} required />
                </Field>
                <Field id="billing-number" label="Número de tarjeta">
                  <Input id="billing-number" inputMode="numeric" autoComplete="cc-number" value={cardNumber}
                    onChange={(e) => setCardNumber(e.target.value)} required />
                </Field>
                <div className="grid grid-cols-3 gap-3">
                  <Field id="billing-exp-month" label="Mes">
                    <Input id="billing-exp-month" inputMode="numeric" autoComplete="cc-exp-month" placeholder="MM"
                      value={expMonth} onChange={(e) => setExpMonth(e.target.value)} required />
                  </Field>
                  <Field id="billing-exp-year" label="Año">
                    <Input id="billing-exp-year" inputMode="numeric" autoComplete="cc-exp-year" placeholder="AA"
                      value={expYear} onChange={(e) => setExpYear(e.target.value)} required />
                  </Field>
                  <Field id="billing-cvc" label="CVC">
                    <Input id="billing-cvc" inputMode="numeric" autoComplete="cc-csc" value={cvc}
                      onChange={(e) => setCvc(e.target.value)} required />
                  </Field>
                </div>
              </div>
              {config && (
                <div className="grid gap-2 text-sm">
                  <Checkbox checked={acceptedTerms} onChange={(e) => setAcceptedTerms(e.target.checked)}>
                    Acepto los <a className="underline" href={config.acceptancePermalink} target="_blank" rel="noreferrer">términos de Wompi</a>
                  </Checkbox>
                  <Checkbox checked={acceptedData} onChange={(e) => setAcceptedData(e.target.checked)}>
                    Autorizo el <a className="underline" href={config.personalAuthPermalink} target="_blank" rel="noreferrer">tratamiento de datos personales</a>
                  </Checkbox>
                </div>
              )}
              <div>
                <Button
                  variant="primary"
                  loading={busy}
                  disabled={!config || !acceptedTerms || !acceptedData || !email || !cardNumber || !cvc}
                  onClick={checkout}
                >
                  {subscription ? 'Actualizar método de pago' : 'Empezar prueba gratuita'}
                </Button>
              </div>
              {threeDsHtml && (
                <div className="grid gap-2">
                  <p role="status">Completa la autenticación de tu banco:</p>
                  <ThreeDsFrame key={threeDsHtml} html={threeDsHtml} />
                </div>
              )}
            </div>
          </DataPanel>
        </>
      )}
      {confirmingCharge && subscription && (
        <ConfirmChargeDialog
          subscription={subscription}
          submitting={busy}
          onClose={() => setConfirmingCharge(false)}
          onConfirm={() => void act('charge-now')}
        />
      )}
    </div>
  )
}
