import { useMemo, useState } from 'react'
import type { FormEvent } from 'react'
import { CheckCircle2, Plus } from 'lucide-react'
import { useNavigate } from 'react-router'
import { useAuth } from '../../auth/hooks/use-auth'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { canPostEntries } from '../../companies/utils/role-permissions'
import { DataPanel } from '../../layout/components/data-panel'
import { PageTitle } from '../../layout/components/page-title'
import { ApiError } from '../../lib/http'
import { useApiCatalog } from '../../lib/hooks/use-api-catalog'
import { Alert } from '../../ui/components/alert'
import { Badge } from '../../ui/components/badge'
import { Button } from '../../ui/components/button'
import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import { Select } from '../../ui/components/select'
import { CatalogLoadAlert } from '../components/catalog-load-alert'
import { JournalLineEditor } from '../components/journal-line-editor'
import { DEFAULT_CURRENCY_BY_COUNTRY } from '../constants/default-currency'
import { useCurrentPeriod } from '../hooks/use-current-period'
import type { Account } from '../types/account'
import type { CostCenter, Currency, Party } from '../types/catalogs'
import type { DraftLine } from '../types/journal-draft'
import type { VoucherType } from '../types/voucher-type'
import { defaultEntryDate, localToday } from '../utils/default-entry-date'
import { formatCents } from '../utils/formatters'
import { catalogOptions } from '../utils/catalog-options'
import { amountToCents, draftTotals, isLineComplete } from '../utils/journal-balance'
import { findUnavailableAccounts, postJournalEntry } from '../utils/journal-api'
import { newDraftLine } from '../utils/new-draft-line'
import { unavailableAccountsMessage } from '../utils/unavailable-accounts-message'

export const NewJournalEntryPage = () => {
  const navigate = useNavigate()
  const { accessToken, activeCompany } = useAuth()
  const { company, terms } = useActiveCompany()
  const { periods, current } = useCurrentPeriod()

  const active = { isActive: 'true' }
  const accounts = useApiCatalog<Account>('/accounts', active)
  const voucherTypesCatalog = useApiCatalog<VoucherType>('/voucher-types', active)
  const costCenters = useApiCatalog<CostCenter>('/cost-centers', active)
  const parties = useApiCatalog<Party>('/parties', active)
  const currenciesCatalog = useApiCatalog<Currency>('/currencies', active, { global: true })

  const postingAccounts = useMemo(() => accounts.items.filter((a) => a.allowsPosting), [accounts.items])
  const accountOptions = useMemo(() => catalogOptions(postingAccounts), [postingAccounts])
  const costCenterOptions = useMemo(() => catalogOptions(costCenters.items), [costCenters.items])
  const partyOptions = useMemo(() => catalogOptions(parties.items), [parties.items])
  const voucherTypes = voucherTypesCatalog.items
  const currencies = currenciesCatalog.items
  const openPeriods = periods.filter((p) => p.status === 'Open')

  const [voucherTypeId, setVoucherTypeId] = useState('')
  const [periodId, setPeriodId] = useState('')
  const [entryDate, setEntryDate] = useState('')
  const [today] = useState(localToday)
  const [currencyCode, setCurrencyCode] = useState('')
  const [description, setDescription] = useState('')
  const [folio, setFolio] = useState('')
  const [lines, setLines] = useState<DraftLine[]>([newDraftLine(1), newDraftLine(2)])
  const [nextKey, setNextKey] = useState(3)
  const [submitting, setSubmitting] = useState(false)
  const [error, setError] = useState<string | null>(null)

  // Valores efectivos: lo elegido por el usuario o un valor por defecto razonable.
  const effectiveVoucherTypeId = voucherTypeId || voucherTypes[0]?.publicId || ''
  const manualNumbering = voucherTypes.find((v) => v.publicId === effectiveVoucherTypeId)?.numberingMode === 'Manual'
  const folioValid = !manualNumbering || /^[1-9]\d{0,17}$/.test(folio.trim())
  const effectivePeriod = openPeriods.find((p) => p.publicId === periodId) ?? (current?.status === 'Open' ? current : openPeriods.at(-1))
  const effectiveDate = entryDate || defaultEntryDate(effectivePeriod, today)
  const preferredCurrency = (company && DEFAULT_CURRENCY_BY_COUNTRY[company.countryCode]) || currencies[0]?.code || ''
  const effectiveCurrency = currencyCode || (currencies.some((c) => c.code === preferredCurrency) ? preferredCurrency : currencies[0]?.code || '')

  const { debitCents, creditCents } = draftTotals(lines, company?.countryCode)
  const difference = debitCents - creditCents
  const accountOf = (line: DraftLine) => postingAccounts.find((a) => a.publicId === line.accountPublicId)
  const linesComplete = lines.length >= 2 && lines.every((l) => isLineComplete(l, accountOf(l), company?.countryCode))
  const dateInPeriod = effectivePeriod ? effectiveDate >= effectivePeriod.startDate && effectiveDate <= effectivePeriod.endDate : false
  const canSubmit =
    !submitting &&
    Boolean(effectiveVoucherTypeId && effectivePeriod && effectiveCurrency && description.trim()) &&
    dateInPeriod &&
    folioValid &&
    linesComplete &&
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
            { one: 'Elige otra en su línea; no se contabilizó nada.', many: 'Elige otras en sus líneas; no se contabilizó nada.' },
          ),
        )
        const unavailableIds = new Set(unavailable.map((a) => a.publicId))
        setLines((all) =>
          all.map((l) => (unavailableIds.has(l.accountPublicId) ? { ...l, accountPublicId: '', costCenterPublicId: '', partyPublicId: '' } : l)),
        )
        accounts.reload()
        setSubmitting(false)
        return
      }
      const result = await postJournalEntry(
        activeCompany.companyPublicId,
        {
          voucherTypePublicId: effectiveVoucherTypeId,
          accountingPeriodPublicId: effectivePeriod.publicId,
          entryDate: effectiveDate,
          description: description.trim(),
          lines: lines.map((l) => ({
            accountPublicId: l.accountPublicId,
            costCenterPublicId: l.costCenterPublicId || null,
            partyPublicId: l.partyPublicId || null,
            currencyCode: effectiveCurrency,
            debitAmount: amountToCents(l.debit, company?.countryCode) / 100,
            creditAmount: amountToCents(l.credit, company?.countryCode) / 100,
            description: l.description.trim() || null,
          })),
          ...(manualNumbering ? { sequenceNumber: Number(folio.trim()) } : {}),
        },
        accessToken,
      )
      navigate(`/polizas/${result.publicId}`, { replace: true })
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo contabilizar. Intenta de nuevo.')
      setSubmitting(false)
    }
  }

  if (!canPostEntries(activeCompany)) {
    return <Alert tone="warning">Tu rol en esta empresa solo permite consultar.</Alert>
  }

  return (
    <form className="grid content-start gap-5" onSubmit={onSubmit} noValidate>
      <PageTitle section={terms.entries} title={terms.newEntry} description="Captura la cabecera y las líneas; solo se contabiliza si cuadra." />

      {error && <Alert tone="error">{error}</Alert>}
      <CatalogLoadAlert
        catalogs={[
          { name: 'cuentas', state: accounts },
          { name: terms.voucherTypes.toLowerCase(), state: voucherTypesCatalog },
          { name: 'centros de costo', state: costCenters },
          { name: terms.thirdParties.toLowerCase(), state: parties },
          { name: 'monedas', state: currenciesCatalog },
        ]}
      />
      {openPeriods.length === 0 && <Alert tone="warning">No hay períodos abiertos: crea o reabre un período para contabilizar.</Alert>}

      <section className="grid grid-cols-1 gap-3 rounded-md border border-line bg-surface p-4.5 shadow-card md:grid-cols-4">
        <Field id="entry-voucher-type" label={terms.voucherType}>
          <Select id="entry-voucher-type" value={effectiveVoucherTypeId} onChange={(e) => setVoucherTypeId(e.target.value)}>
            {voucherTypes.map((v) => (
              <option key={v.publicId} value={v.publicId}>
                {v.code} · {v.name}
              </option>
            ))}
          </Select>
        </Field>
        <Field id="entry-period" label="Período">
          <Select id="entry-period" value={effectivePeriod?.publicId ?? ''} onChange={(e) => setPeriodId(e.target.value)}>
            {openPeriods.map((p) => (
              <option key={p.publicId} value={p.publicId}>
                {p.name}
              </option>
            ))}
          </Select>
        </Field>
        <Field id="entry-date" label="Fecha" tone={dateInPeriod ? 'default' : 'error'} help={dateInPeriod ? undefined : 'La fecha debe caer dentro del período.'}>
          <Input id="entry-date" type="date" value={effectiveDate} onChange={(e) => setEntryDate(e.target.value)} invalid={!dateInPeriod} />
        </Field>
        <Field id="entry-currency" label="Moneda" help="Una sola moneda por asiento.">
          <Select id="entry-currency" value={effectiveCurrency} onChange={(e) => setCurrencyCode(e.target.value)}>
            {currencies.map((c) => (
              <option key={c.code} value={c.code}>
                {c.code} · {c.name}
              </option>
            ))}
          </Select>
        </Field>
        {manualNumbering && (
          <Field
            id="entry-folio"
            label={terms.sequence}
            tone={folio && !folioValid ? 'error' : 'default'}
            help={folio && !folioValid ? `El ${terms.sequence.toLowerCase()} es un número entero mayor que cero.` : `Este ${terms.voucherType.toLowerCase()} se numera a mano.`}
          >
            <Input id="entry-folio" inputMode="numeric" mono value={folio} invalid={Boolean(folio) && !folioValid} onChange={(e) => setFolio(e.target.value)} />
          </Field>
        )}
        <Field id="entry-description" label="Descripción" className={manualNumbering ? 'md:col-span-3' : 'md:col-span-4'}>
          <Input id="entry-description" maxLength={500} value={description} onChange={(e) => setDescription(e.target.value)} />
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
                  {terms.balanced}
                </Badge>
              ) : (
                <Badge tone="warning">Diferencia: {formatCents(Math.abs(difference), company?.countryCode)}</Badge>
              )}
              <Button type="submit" size="md" variant="primary" disabled={!canSubmit} loading={submitting}>
                Contabilizar
              </Button>
            </div>
          </div>
        }
      >
        {lines.map((line, index) => (
          <JournalLineEditor
            key={line.key}
            index={index}
            line={line}
            accounts={postingAccounts}
            accountOptions={accountOptions}
            costCenterOptions={costCenterOptions}
            partyOptions={partyOptions}
            canRemove={lines.length > 2}
            onChange={updateLine}
            onRemove={() => setLines((all) => all.filter((l) => l.key !== line.key))}
          />
        ))}
      </DataPanel>
    </form>
  )
}
