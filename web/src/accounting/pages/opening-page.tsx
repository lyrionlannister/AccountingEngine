import { useMemo, useState } from 'react'
import type { FormEvent } from 'react'
import { CheckCircle2, Plus } from 'lucide-react'
import { useAuth } from '../../auth/hooks/use-auth'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { isAdmin } from '../../companies/utils/role-permissions'
import { DataPanel } from '../../layout/components/data-panel'
import { PageTitle } from '../../layout/components/page-title'
import { QueryBoundary } from '../../layout/components/query-boundary'
import { ApiError } from '../../lib/http'
import { useApiCatalog } from '../../lib/hooks/use-api-catalog'
import { Alert } from '../../ui/components/alert'
import { Badge } from '../../ui/components/badge'
import { Button } from '../../ui/components/button'
import { Field } from '../../ui/components/field'
import { Select } from '../../ui/components/select'
import { Table } from '../../ui/components/table'
import { CatalogLoadAlert } from '../components/catalog-load-alert'
import { OpeningLineEditor } from '../components/opening-line-editor'
import { DEFAULT_CURRENCY_BY_COUNTRY } from '../constants/default-currency'
import { useCurrentPeriod } from '../hooks/use-current-period'
import type { Account } from '../types/account'
import type { Currency } from '../types/catalogs'
import type { DraftLine } from '../types/journal-draft'
import type { OpeningBalance } from '../types/opening'
import { formatCents, toCents } from '../utils/formatters'
import { catalogOptions } from '../utils/catalog-options'
import { amountToCents, draftTotals, isLineComplete } from '../utils/journal-balance'
import { findUnavailableAccounts, postOpening } from '../utils/journal-api'
import { newDraftLine } from '../utils/new-draft-line'
import { unavailableAccountsMessage } from '../utils/unavailable-accounts-message'

/**
 * Apertura de la empresa: sus saldos iniciales, todos de una vez y en una moneda. Se carga una sola vez; los períodos
 * siguientes arrastran los saldos solos. Solo se guarda si cuadra.
 */
export const OpeningPage = () => {
  const { accessToken, activeCompany } = useAuth()
  const { company, terms } = useActiveCompany()
  const { periods, loading: periodsLoading } = useCurrentPeriod()
  const admin = isAdmin(activeCompany)

  const openPeriods = periods.filter((p) => p.status === 'Open')
  const [periodId, setPeriodId] = useState('')
  const [currencyCode, setCurrencyCode] = useState('')
  const [lines, setLines] = useState<DraftLine[]>([newDraftLine(1), newDraftLine(2)])
  const [nextKey, setNextKey] = useState(3)
  const [submitting, setSubmitting] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const effectivePeriod = openPeriods.find((p) => p.publicId === periodId) ?? openPeriods[0]
  const active = { isActive: 'true' }
  const accounts = useApiCatalog<Account>('/accounts', active)
  const currenciesCatalog = useApiCatalog<Currency>('/currencies', active, { global: true })
  const saved = useApiCatalog<OpeningBalance>(effectivePeriod ? '/opening-balances' : null, { period: effectivePeriod?.publicId })

  const accountOptions = useMemo(() => catalogOptions(accounts.items.filter((a) => a.allowsPosting)), [accounts.items])
  const currencies = currenciesCatalog.items
  const preferredCurrency = (company && DEFAULT_CURRENCY_BY_COUNTRY[company.countryCode]) || ''
  const effectiveCurrency = currencyCode || (currencies.some((c) => c.code === preferredCurrency) ? preferredCurrency : currencies[0]?.code || '')
  const savedLines = saved.items

  const { debitCents, creditCents } = draftTotals(lines, company?.countryCode)
  const difference = debitCents - creditCents
  const accountIds = lines.map((l) => l.accountPublicId).filter(Boolean)
  const repeatedAccount = new Set(accountIds).size !== accountIds.length
  const canSubmit =
    !submitting &&
    Boolean(effectivePeriod && effectiveCurrency) &&
    lines.length >= 2 &&
    lines.every((l) => isLineComplete(l, undefined, company?.countryCode)) &&
    !repeatedAccount &&
    debitCents > 0 &&
    difference === 0

  const updateLine = (updated: DraftLine) => setLines((all) => all.map((l) => (l.key === updated.key ? updated : l)))

  const addLine = () => {
    setLines((all) => [...all, newDraftLine(nextKey)])
    setNextKey((k) => k + 1)
  }

  const onSubmit = async (e: FormEvent) => {
    e.preventDefault()
    if (!canSubmit || !accessToken || !activeCompany || !effectivePeriod) return
    setSubmitting(true)
    setError(null)
    try {
      const unavailable = await findUnavailableAccounts(
        activeCompany.companyPublicId,
        lines.map((l) => ({ publicId: l.accountPublicId, label: accountOptions.find((o) => o.value === l.accountPublicId)?.label ?? l.accountPublicId })),
        accessToken,
      )
      if (unavailable.length > 0) {
        setError(
          unavailableAccountsMessage(
            unavailable.map((a) => a.label),
            { one: 'Elige otra en su línea; no se guardó nada.', many: 'Elige otras en sus líneas; no se guardó nada.' },
          ),
        )
        const unavailableIds = new Set(unavailable.map((a) => a.publicId))
        setLines((all) => all.map((l) => (unavailableIds.has(l.accountPublicId) ? { ...l, accountPublicId: '' } : l)))
        accounts.reload()
        setSubmitting(false)
        return
      }
      await postOpening(
        activeCompany.companyPublicId,
        {
          accountingPeriodPublicId: effectivePeriod.publicId,
          currencyCode: effectiveCurrency,
          lines: lines.map((l) => ({
            accountPublicId: l.accountPublicId,
            debitAmount: amountToCents(l.debit, company?.countryCode) / 100,
            creditAmount: amountToCents(l.credit, company?.countryCode) / 100,
          })),
        },
        accessToken,
      )
      setSubmitting(false)
      saved.reload()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo guardar la apertura. Intenta de nuevo.')
      setSubmitting(false)
    }
  }

  const header = (
    <PageTitle
      section="Contabilidad"
      title={terms.opening}
      description="Saldos con los que la empresa empieza en el sistema. Se cargan una sola vez; los períodos siguientes los arrastran solos."
    />
  )

  if (savedLines.length > 0) {
    return (
      <div className="grid content-start gap-5">
        {header}
        <DataPanel>
          <Table
            columns={[
              {
                key: 'account',
                header: 'Cuenta',
                render: (o) => (
                  <>
                    <span className="font-mono tabular-nums text-muted">{o.accountCode}</span> <span>{o.accountName}</span>
                  </>
                ),
              },
              { key: 'currency', header: 'Moneda', render: (o) => o.currencyCode },
              { key: 'debit', header: terms.debit, align: 'right', render: (o) => <span className="tabular-nums">{formatCents(toCents(o.debitAmount), company?.countryCode)}</span> },
              { key: 'credit', header: terms.credit, align: 'right', render: (o) => <span className="tabular-nums">{formatCents(toCents(o.creditAmount), company?.countryCode)}</span> },
            ]}
            rows={savedLines}
            rowKey={(o) => o.accountPublicId}
            empty="Sin saldos iniciales"
          />
        </DataPanel>
      </div>
    )
  }

  if (!admin) {
    return (
      <div className="grid content-start gap-5">
        {header}
        <QueryBoundary loading={saved.loading} error={saved.error} onRetry={saved.reload}>
          <Alert tone="info">Solo un administrador puede cargar la apertura.</Alert>
        </QueryBoundary>
      </div>
    )
  }

  return (
    <form className="grid content-start gap-5" onSubmit={onSubmit} noValidate>
      {header}

      {error && <Alert tone="error">{error}</Alert>}
      <CatalogLoadAlert
        catalogs={[
          { name: 'cuentas', state: accounts },
          { name: 'monedas', state: currenciesCatalog },
          { name: 'saldos de apertura guardados', state: saved },
        ]}
      />
      {!periodsLoading && openPeriods.length === 0 && <Alert tone="warning">No hay períodos abiertos: crea uno para cargar la apertura.</Alert>}
      {repeatedAccount && <Alert tone="warning">Cada cuenta puede aparecer una sola vez en la apertura.</Alert>}

      <section className="grid grid-cols-1 gap-3 rounded-md border border-line bg-surface p-4.5 shadow-card md:grid-cols-2">
        <Field id="opening-period" label="Período" help="Normalmente el primer período de la empresa en el sistema.">
          <Select id="opening-period" value={effectivePeriod?.publicId ?? ''} onChange={(e) => setPeriodId(e.target.value)}>
            {openPeriods.map((p) => (
              <option key={p.publicId} value={p.publicId}>
                {p.name}
              </option>
            ))}
          </Select>
        </Field>
        <Field id="opening-currency" label="Moneda">
          <Select id="opening-currency" value={effectiveCurrency} onChange={(e) => setCurrencyCode(e.target.value)}>
            {currencies.map((c) => (
              <option key={c.code} value={c.code}>
                {c.code} · {c.name}
              </option>
            ))}
          </Select>
        </Field>
      </section>

      <DataPanel
        footer={
          <div className="flex flex-wrap items-center justify-between gap-3">
            <Button size="md" variant="secondary" onClick={addLine}>
              <Plus className="size-3.5" aria-hidden />
              Agregar línea
            </Button>
            <div className="flex flex-wrap items-center gap-4 font-mono text-[12.5px] tabular-nums">
              <span>{terms.debit} {formatCents(debitCents, company?.countryCode)}</span>
              <span>{terms.credit} {formatCents(creditCents, company?.countryCode)}</span>
              {difference === 0 && debitCents > 0 ? (
                <Badge tone="success" icon={<CheckCircle2 className="size-3" aria-hidden />}>
                  Cuadra
                </Badge>
              ) : (
                <Badge tone="warning">Diferencia: {formatCents(Math.abs(difference), company?.countryCode)}</Badge>
              )}
              <Button type="submit" size="md" variant="primary" disabled={!canSubmit} loading={submitting}>
                Guardar apertura
              </Button>
            </div>
          </div>
        }
      >
        {lines.map((line, index) => (
          <OpeningLineEditor
            key={line.key}
            index={index}
            line={line}
            accountOptions={accountOptions}
            canRemove={lines.length > 2}
            onChange={updateLine}
            onRemove={() => setLines((all) => all.filter((l) => l.key !== line.key))}
          />
        ))}
      </DataPanel>
    </form>
  )
}
