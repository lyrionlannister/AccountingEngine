import { useMemo, useState } from 'react'
import { X } from 'lucide-react'
import type { FormEvent } from 'react'
import { Link, useNavigate } from 'react-router'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { DataPanel } from '../../layout/components/data-panel'
import { PageTitle } from '../../layout/components/page-title'
import { QueryBoundary } from '../../layout/components/query-boundary'
import { useApiCatalog } from '../../lib/hooks/use-api-catalog'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import { Button } from '../../ui/components/button'
import { Combobox } from '../../ui/components/combobox'
import { useQueryParams } from '../../lib/hooks/use-query-params'
import type { PagedResult } from '../../lib/types/paged-result'
import { buildPath } from '../../lib/utils/build-path'
import { Badge } from '../../ui/components/badge'
import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import { Pagination } from '../../ui/components/pagination'
import { Select } from '../../ui/components/select'
import { Table } from '../../ui/components/table'
import { ExportButtons } from '../components/export-buttons'
import { journalEntryStatusLabels, JOURNAL_ENTRY_STATUS_TONES } from '../constants/journal-entry-labels'
import { JOURNAL_ENTRIES_PAGE_SIZE } from '../constants/page-sizes'
import { useCurrentPeriod } from '../hooks/use-current-period'
import type { JournalEntryListItem } from '../types/journal-entry'
import type { Account } from '../types/account'
import type { VoucherType } from '../types/voucher-type'
import { catalogOptions } from '../utils/catalog-options'
import { formatAmount, formatDate } from '../utils/formatters'
import { baseCurrencyForCountry } from '../utils/locale'

export const PolizasPage = () => {
  const navigate = useNavigate()
  const { company, terms } = useActiveCompany()
  const { periods, current, loading: periodsLoading } = useCurrentPeriod()
  const { get, page, setFilter, setPage, clearFilters, hasFilters } = useQueryParams()
  const status = get('status')
  const voucherType = get('voucherType')
  const account = get('account')
  const from = get('from')
  const to = get('to')
  const q = get('q')
  const order = get('order') === 'asc' ? 'asc' : 'desc'
  const [search, setSearch] = useState(q)
  const rangeInvalid = Boolean(from && to && from > to)

  // Por defecto, el período en curso del header; la URL puede fijar otro.
  const period = get('period') || current?.publicId || ''
  const waitingForPeriods = periodsLoading && periods.length === 0

  const { data, error, loading, reload } = useApiQuery<PagedResult<JournalEntryListItem>>(
    waitingForPeriods || rangeInvalid
      ? null
      : buildPath('/journal-entries', { page, pageSize: JOURNAL_ENTRIES_PAGE_SIZE, period, status, voucherType, account, from, to, q, order }),
  )
  const voucherTypes = useApiCatalog<VoucherType>('/voucher-types')
  const accounts = useApiCatalog<Account>('/accounts')
  const accountOptions = useMemo(
    () => [{ value: '', label: 'Todas las cuentas' }, ...catalogOptions(accounts.items.filter((a) => a.allowsPosting))],
    [accounts.items],
  )

  const onClear = () => {
    setSearch('')
    clearFilters(['period'])
  }

  const onSearch = (e: FormEvent) => {
    e.preventDefault()
    setFilter('q', search.trim())
  }

  const entries = terms.entries.toLowerCase()

  return (
    <div className="grid content-start gap-5">
      <PageTitle section="Libros" title={terms.entries} description="Libro diario de la empresa, del más reciente al más antiguo." />

      <DataPanel
        toolbar={
          <>
            <Field id="entries-period" label="Período" className="w-40">
              <Select id="entries-period" value={period} onChange={(e) => setFilter('period', e.target.value)}>
                {periods.length === 0 && <option value="">Sin períodos</option>}
                {periods.map((p) => (
                  <option key={p.publicId} value={p.publicId}>
                    {p.name}
                  </option>
                ))}
              </Select>
            </Field>
            <Field id="entries-order" label="Orden" className="w-44">
              <Select id="entries-order" value={order} onChange={(e) => setFilter('order', e.target.value)}>
                <option value="desc">Fecha: reciente primero</option>
                <option value="asc">Fecha: antiguo primero</option>
              </Select>
            </Field>
            <Field id="entries-status" label="Estado" className="w-40">
              <Select id="entries-status" value={status} onChange={(e) => setFilter('status', e.target.value)}>
                <option value="">Todos</option>
                {Object.entries(journalEntryStatusLabels(terms)).map(([value, label]) => (
                  <option key={value} value={value}>
                    {label}
                  </option>
                ))}
              </Select>
            </Field>
            <Field id="entries-voucher-type" label={terms.voucherType} className="w-40">
              <Select id="entries-voucher-type" value={voucherType} onChange={(e) => setFilter('voucherType', e.target.value)}>
                <option value="">Todos</option>
                {voucherTypes.items.map((v) => (
                  <option key={v.publicId} value={v.publicId}>
                    {v.code} · {v.name}
                  </option>
                ))}
              </Select>
            </Field>
            <Field id="entries-account" label="Cuenta" className="w-60">
              <Combobox
                id="entries-account"
                aria-label="Cuenta"
                placeholder="Todas las cuentas"
                options={accountOptions}
                value={account}
                onChange={(value) => setFilter('account', value)}
              />
            </Field>
            <Field id="entries-from" label="Desde" className="w-40">
              <Input id="entries-from" type="date" value={from} onChange={(e) => setFilter('from', e.target.value)} />
            </Field>
            <Field
              id="entries-to"
              label="Hasta"
              className="w-40"
              tone={rangeInvalid ? 'error' : 'default'}
              help={rangeInvalid ? '"Hasta" es anterior a "Desde".' : undefined}
            >
              <Input id="entries-to" type="date" value={to} invalid={rangeInvalid} onChange={(e) => setFilter('to', e.target.value)} />
            </Field>
            <form role="search" onSubmit={onSearch} className="min-w-48 flex-1">
              <Field id="entries-search" label="Buscar">
                <Input
                  id="entries-search"
                  type="search"
                  placeholder="Descripción o referencia de origen"
                  value={search}
                  onChange={(e) => setSearch(e.target.value)}
                />
              </Field>
            </form>
            <ExportButtons
              path={
                period && !rangeInvalid
                  ? buildPath('/journal-entries/export', { period, status, voucherType, account, from, to, q, order })
                  : null
              }
              fileNameBase={entries}
              label={entries}
            />
            {hasFilters(['period']) && (
              <Button size="md" variant="ghost" className="self-end" onClick={onClear}>
                <X className="size-3.5" aria-hidden />
                Limpiar filtros
              </Button>
            )}
          </>
        }
        footer={
          data ? (
            data.totalPages > 1 ? (
              <Pagination page={data.page} pageCount={data.totalPages} totalLabel={`${data.totalItems} ${entries}`} onChange={setPage} />
            ) : (
              <span className="text-[11.5px] text-muted">{`${data.totalItems} ${data.totalItems === 1 ? terms.entry.toLowerCase() : entries}`}</span>
            )
          ) : undefined
        }
      >
        <QueryBoundary loading={(loading && !data) || waitingForPeriods} error={error} onRetry={reload}>
          <Table
            columns={[
              { key: 'date', header: 'Fecha', render: (e) => <span className="tabular-nums">{formatDate(e.entryDate, company?.countryCode)}</span> },
              { key: 'type', header: 'Tipo', render: (e) => <span className="font-mono">{e.voucherTypeCode}</span> },
              {
                key: 'folio',
                header: terms.sequence,
                render: (e) => (
                  <Link to={`/polizas/${e.publicId}`} className="font-mono tabular-nums text-text underline-offset-2 hover:underline">
                    {e.sequenceNumber ?? '—'}
                  </Link>
                ),
              },
              { key: 'description', header: 'Descripción', render: (e) => <span className="whitespace-normal">{e.description}</span> },
              {
                key: 'amount',
                header: `Importe (${baseCurrencyForCountry(company?.countryCode)})`,
                align: 'right',
                render: (e) => <span className="font-mono tabular-nums">{e.totalAmount != null ? formatAmount(e.totalAmount, company?.countryCode) : '—'}</span>,
              },
              {
                key: 'status',
                header: 'Estado',
                render: (e) => <Badge tone={JOURNAL_ENTRY_STATUS_TONES[e.status]}>{journalEntryStatusLabels(terms)[e.status]}</Badge>,
              },
            ]}
            rows={[...(data?.items ?? [])].sort((a, b) => order === 'asc' ? a.entryDate.localeCompare(b.entryDate) : b.entryDate.localeCompare(a.entryDate))}
            rowKey={(e) => e.publicId}
            onRowClick={(e) => navigate(`/polizas/${e.publicId}`)}
            empty={`No hay ${entries} con estos filtros.`}
          />
        </QueryBoundary>
      </DataPanel>
    </div>
  )
}
