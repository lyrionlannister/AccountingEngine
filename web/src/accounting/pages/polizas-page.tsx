import { useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useNavigate } from 'react-router'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { DataPanel } from '../../layout/components/data-panel'
import { PageTitle } from '../../layout/components/page-title'
import { QueryBoundary } from '../../layout/components/query-boundary'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import { useQueryParams } from '../../lib/hooks/use-query-params'
import type { PagedResult } from '../../lib/types/paged-result'
import { buildPath } from '../../lib/utils/build-path'
import { Badge } from '../../ui/components/badge'
import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import { Pagination } from '../../ui/components/pagination'
import { Select } from '../../ui/components/select'
import { Table } from '../../ui/components/table'
import { JOURNAL_ENTRY_STATUS_LABELS, JOURNAL_ENTRY_STATUS_TONES } from '../constants/journal-entry-labels'
import { CATALOG_PAGE_SIZE, JOURNAL_ENTRIES_PAGE_SIZE } from '../constants/page-sizes'
import { useCurrentPeriod } from '../hooks/use-current-period'
import type { JournalEntryListItem } from '../types/journal-entry'
import type { VoucherType } from '../types/voucher-type'
import { formatDate } from '../utils/formatters'

export const PolizasPage = () => {
  const navigate = useNavigate()
  const { terms } = useActiveCompany()
  const { periods, current, loading: periodsLoading } = useCurrentPeriod()
  const { get, page, setFilter, setPage } = useQueryParams()
  const status = get('status')
  const voucherType = get('voucherType')
  const q = get('q')
  const [search, setSearch] = useState(q)

  // Por defecto, el período en curso del header; la URL puede fijar otro.
  const period = get('period') || current?.publicId || ''
  const waitingForPeriods = periodsLoading && periods.length === 0

  const { data, error, loading, reload } = useApiQuery<PagedResult<JournalEntryListItem>>(
    waitingForPeriods
      ? null
      : buildPath('/journal-entries', { page, pageSize: JOURNAL_ENTRIES_PAGE_SIZE, period, status, voucherType, q }),
  )
  const { data: voucherTypes } = useApiQuery<PagedResult<VoucherType>>(buildPath('/voucher-types', { pageSize: CATALOG_PAGE_SIZE }))

  const onSearch = (e: FormEvent) => {
    e.preventDefault()
    setFilter('q', search.trim())
  }

  const entries = terms.entries.toLowerCase()

  return (
    <div className="grid content-start gap-5">
      <PageTitle section="Contabilidad" title={terms.entries} description="Libro diario de la empresa, del más reciente al más antiguo." />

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
            <Field id="entries-status" label="Estado" className="w-40">
              <Select id="entries-status" value={status} onChange={(e) => setFilter('status', e.target.value)}>
                <option value="">Todos</option>
                {Object.entries(JOURNAL_ENTRY_STATUS_LABELS).map(([value, label]) => (
                  <option key={value} value={value}>
                    {label}
                  </option>
                ))}
              </Select>
            </Field>
            <Field id="entries-voucher-type" label="Tipo" className="w-40">
              <Select id="entries-voucher-type" value={voucherType} onChange={(e) => setFilter('voucherType', e.target.value)}>
                <option value="">Todos</option>
                {(voucherTypes?.items ?? []).map((v) => (
                  <option key={v.publicId} value={v.publicId}>
                    {v.code} · {v.name}
                  </option>
                ))}
              </Select>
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
          </>
        }
        footer={
          data && data.totalPages > 1 ? (
            <Pagination page={data.page} pageCount={data.totalPages} totalLabel={`${data.totalItems} ${entries}`} onChange={setPage} />
          ) : undefined
        }
      >
        <QueryBoundary loading={(loading && !data) || waitingForPeriods} error={error} onRetry={reload}>
          <Table
            columns={[
              { key: 'date', header: 'Fecha', render: (e) => <span className="tabular-nums">{formatDate(e.entryDate)}</span> },
              { key: 'type', header: 'Tipo', render: (e) => <span className="font-mono">{e.voucherTypeCode}</span> },
              {
                key: 'folio',
                header: 'Folio',
                render: (e) => (
                  <Link to={`/polizas/${e.publicId}`} className="font-mono tabular-nums text-text underline-offset-2 hover:underline">
                    {e.sequenceNumber ?? '—'}
                  </Link>
                ),
              },
              { key: 'description', header: 'Descripción', render: (e) => <span className="whitespace-normal">{e.description}</span> },
              {
                key: 'status',
                header: 'Estado',
                render: (e) => <Badge tone={JOURNAL_ENTRY_STATUS_TONES[e.status]}>{JOURNAL_ENTRY_STATUS_LABELS[e.status]}</Badge>,
              },
            ]}
            rows={data?.items ?? []}
            rowKey={(e) => e.publicId}
            onRowClick={(e) => navigate(`/polizas/${e.publicId}`)}
            empty={`No hay ${entries} con estos filtros.`}
          />
        </QueryBoundary>
      </DataPanel>
    </div>
  )
}
