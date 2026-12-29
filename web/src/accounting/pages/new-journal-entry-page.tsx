import { useEffect, useMemo, useState } from 'react'
import type { FormEvent } from 'react'
import { Plus } from 'lucide-react'
import { useNavigate, useSearchParams } from 'react-router'
import { useAuth } from '../../auth/hooks/use-auth'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { canPostEntries } from '../../companies/utils/role-permissions'
import { DataPanel } from '../../layout/components/data-panel'
import { PageTitle } from '../../layout/components/page-title'
import { ApiError } from '../../lib/http'
import { useApiCatalog } from '../../lib/hooks/use-api-catalog'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import { Select } from '../../ui/components/select'
import { CatalogLoadAlert } from '../components/catalog-load-alert'
import { JournalBalanceT } from '../components/journal-balance-t'
import { JournalLineEditor } from '../components/journal-line-editor'
import { DEFAULT_CURRENCY_BY_COUNTRY } from '../constants/default-currency'
import { useCurrentPeriod } from '../hooks/use-current-period'
import type { Account } from '../types/account'
import type { CostCenter, Currency, Party } from '../types/catalogs'
import type { DraftLine } from '../types/journal-draft'
import type { JournalEntryDetail } from '../types/journal-entry'
import type { VoucherType } from '../types/voucher-type'
import { defaultEntryDate, localToday } from '../utils/default-entry-date'
import { formatAmount } from '../utils/formatters'
import { catalogOptions } from '../utils/catalog-options'
import { amountToCents, draftTotals, isLineComplete } from '../utils/journal-balance'
import {
  createJournalEntryDraft,
  findUnavailableAccounts,
  postJournalEntry,
  postJournalEntryDraft,
  updateJournalEntryDraft,
} from '../utils/journal-api'
import { newDraftLine } from '../utils/new-draft-line'
import { unavailableAccountsMessage } from '../utils/unavailable-accounts-message'

export const NewJournalEntryPage = () => {
  const navigate = useNavigate()
  const [searchParams] = useSearchParams()
  const draftPublicId = searchParams.get('borrador')
  const draftQuery = useApiQuery<JournalEntryDetail>(
    draftPublicId ? `/journal-entries/${encodeURIComponent(draftPublicId)}` : null,
  )
  const { activeCompany } = useAuth()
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
  const [pendingAction, setPendingAction] = useState<'post' | 'draft' | null>(null)
  const submitting = pendingAction !== null
  const [error, setError] = useState<string | null>(null)
  const [draftLoadedFor, setDraftLoadedFor] = useState<string | null>(null)

  // Editar un borrador guardado: se precarga una sola vez con lo que trae el detalle.
  useEffect(() => {
    const draft = draftQuery.data
    if (!draft || draftLoadedFor === draft.publicId) return
    setDraftLoadedFor(draft.publicId)
    if (draft.status !== 'Draft') return
    setVoucherTypeId(draft.voucherTypePublicId)
    setPeriodId(draft.accountingPeriodPublicId)
    setEntryDate(draft.entryDate)
    setCurrencyCode(draft.lines[0]?.currencyCode ?? '')
    setDescription(draft.description)
    setLines(
      draft.lines.map((line, index) => ({
        key: index + 1,
        accountPublicId: line.accountPublicId,
        costCenterPublicId: line.costCenterPublicId ?? '',
        partyPublicId: line.partyPublicId ?? '',
        debit: line.debitAmount > 0 ? formatAmount(line.debitAmount, company?.countryCode) : '',
        credit: line.creditAmount > 0 ? formatAmount(line.creditAmount, company?.countryCode) : '',
        description: line.description ?? '',
      })),
    )
    setNextKey(draft.lines.length + 1)
  }, [draftQuery.data, draftLoadedFor, company?.countryCode])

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
  const draftReady = !draftPublicId || draftLoadedFor === draftPublicId
  const editingDraft = Boolean(draftPublicId && draftQuery.data?.status === 'Draft')
  const canSubmit =
    !submitting &&
    draftReady &&
    Boolean(effectiveVoucherTypeId && effectivePeriod && effectiveCurrency && description.trim()) &&
    dateInPeriod &&
    folioValid &&
    linesComplete &&
    debitCents > 0 &&
    difference === 0
  // Guardar borrador no exige cuadre ni folio: basta la cabecera y una línea completa. Las líneas
  // totalmente vacías se ignoran; una línea a medias sí bloquea, para no perderla en silencio.
  const filledLines = lines.filter(
    (l) => l.accountPublicId || amountToCents(l.debit, company?.countryCode) > 0 || amountToCents(l.credit, company?.countryCode) > 0 || l.description.trim(),
  )
  const canSaveDraft =
    !submitting &&
    draftReady &&
    Boolean(effectiveVoucherTypeId && effectivePeriod && effectiveCurrency && description.trim()) &&
    dateInPeriod &&
    filledLines.length >= 1 &&
    filledLines.every((l) => isLineComplete(l, accountOf(l), company?.countryCode))

  const updateLine = (updated: DraftLine) => setLines((all) => all.map((l) => (l.key === updated.key ? updated : l)))

  const addLine = () => {
    setLines((all) => [...all, newDraftLine(nextKey)])
    setNextKey((k) => k + 1)
  }

  const buildBody = (linesToSend: DraftLine[]) => ({
    voucherTypePublicId: effectiveVoucherTypeId,
    accountingPeriodPublicId: effectivePeriod!.publicId,
    entryDate: effectiveDate,
    description: description.trim(),
    lines: linesToSend.map((l) => ({
      accountPublicId: l.accountPublicId,
      costCenterPublicId: l.costCenterPublicId || null,
      partyPublicId: l.partyPublicId || null,
      currencyCode: effectiveCurrency,
      debitAmount: amountToCents(l.debit, company?.countryCode) / 100,
      creditAmount: amountToCents(l.credit, company?.countryCode) / 100,
      description: l.description.trim() || null,
    })),
  })

  const onSaveDraft = async () => {
    if (!canSaveDraft || !activeCompany || !effectivePeriod) return
    setPendingAction('draft')
    setError(null)
    try {
      const result = editingDraft
        ? await updateJournalEntryDraft(activeCompany.companyPublicId, draftPublicId!, buildBody(filledLines))
        : await createJournalEntryDraft(activeCompany.companyPublicId, buildBody(filledLines))
      navigate(`/polizas/${result.publicId}`, { replace: true })
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo guardar el borrador. Intenta de nuevo.')
      setPendingAction(null)
    }
  }

  const onSubmit = async (e: FormEvent) => {
    e.preventDefault()
    if (!canSubmit || !activeCompany || !effectivePeriod) return
    setPendingAction('post')
    setError(null)
    try {
      const unavailable = await findUnavailableAccounts(
        activeCompany.companyPublicId,
        lines.map((l) => ({ publicId: l.accountPublicId, label: accountOptions.find((o) => o.value === l.accountPublicId)?.label ?? l.accountPublicId })),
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
        setPendingAction(null)
        return
      }
      const result = editingDraft
        ? await updateJournalEntryDraft(activeCompany.companyPublicId, draftPublicId!, buildBody(lines)).then((saved) =>
            postJournalEntryDraft(activeCompany.companyPublicId, saved.publicId, {
              ...(manualNumbering ? { sequenceNumber: Number(folio.trim()) } : {}),
            }),
          )
        : await postJournalEntry(activeCompany.companyPublicId, {
            ...buildBody(lines),
            ...(manualNumbering ? { sequenceNumber: Number(folio.trim()) } : {}),
          })
      navigate(`/polizas/${result.publicId}`, { replace: true })
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo contabilizar. Intenta de nuevo.')
      setPendingAction(null)
    }
  }

  if (!canPostEntries(activeCompany)) {
    return <Alert tone="warning">Tu rol en esta empresa solo permite consultar.</Alert>
  }

  return (
    <form className="grid content-start gap-5" onSubmit={onSubmit} noValidate>
      <PageTitle
        section={terms.entries}
        title={editingDraft ? 'Editar borrador' : terms.newEntry}
        description="Captura la cabecera y las líneas; guarda el borrador sin cuadrar o contabiliza si cuadra."
      />

      {error && <Alert tone="error">{error}</Alert>}
      {draftPublicId && draftQuery.error && (
        <Alert tone="error">No se pudo cargar el borrador. Vuelve a la lista e inténtalo de nuevo.</Alert>
      )}
      {draftPublicId && draftQuery.data && draftQuery.data.status !== 'Draft' && (
        <Alert tone="warning">Este comprobante ya no está en borrador; no se puede editar.</Alert>
      )}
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

      <DataPanel>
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

      {/* Cuadre vivo siempre visible al capturar, aunque haya muchas líneas. */}
      <div className="sticky bottom-3 z-10 flex flex-wrap items-center justify-between gap-3 rounded-md border border-line bg-surface px-4.5 py-3 shadow-raised">
        <Button size="md" variant="secondary" onClick={addLine}>
          <Plus className="size-3.5" aria-hidden />
          Agregar línea
        </Button>
        <JournalBalanceT
          debitCents={debitCents}
          creditCents={creditCents}
          debitLabel={terms.debit}
          creditLabel={terms.credit}
          balancedLabel={terms.balanced}
          countryCode={company?.countryCode}
        />
        <div className="flex flex-wrap items-center gap-2">
          <Button size="md" variant="secondary" disabled={!canSaveDraft} loading={pendingAction === 'draft'} onClick={onSaveDraft}>
            {editingDraft ? 'Guardar cambios' : 'Guardar borrador'}
          </Button>
          <Button type="submit" size="md" variant="primary" disabled={!canSubmit} loading={pendingAction === 'post'}>
            Contabilizar
          </Button>
        </div>
      </div>
    </form>
  )
}
