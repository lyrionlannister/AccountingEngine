import { useMemo } from 'react'
import { Link } from 'react-router'
import { useAuth } from '../../auth/hooks/use-auth'
import { readTokenClaims } from '../../auth/utils/token-claims'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { DataPanel } from '../../layout/components/data-panel'
import { PageTitle } from '../../layout/components/page-title'
import { QueryBoundary } from '../../layout/components/query-boundary'
import { useApiCatalog } from '../../lib/hooks/use-api-catalog'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import { useQueryParams } from '../../lib/hooks/use-query-params'
import type { PagedResult } from '../../lib/types/paged-result'
import { buildPath } from '../../lib/utils/build-path'
import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import { Pagination } from '../../ui/components/pagination'
import { Select } from '../../ui/components/select'
import { Table } from '../../ui/components/table'
import { auditOperationLabels, AUDIT_PAGE_SIZE } from '../constants/audit-labels'
import { useCurrentPeriod } from '../hooks/use-current-period'
import type { Account } from '../types/account'
import type { AuditTrailEntry } from '../types/audit-trail'
import type { CostCenter, Party } from '../types/catalogs'
import type { VoucherType } from '../types/voucher-type'
import { actorLabel } from '../utils/actor-label'
import { formatDateTime } from '../utils/formatters'

const byId = <T extends { publicId: string; code: string; name: string }>(items: T[]) =>
  new Map(items.map((i) => [i.publicId, `${i.code} · ${i.name}`]))

/** Bitácora de operaciones contables de la empresa, de la más reciente a la más antigua. */
export const AuditTrailPage = () => {
  const { accessToken } = useAuth()
  const { terms } = useActiveCompany()
  const currentUser = readTokenClaims(accessToken).sub
  const { periods } = useCurrentPeriod()
  const { get, page, setFilter, setPage } = useQueryParams()
  const operation = get('operation')
  const from = get('from')
  const to = get('to')
  const rangeInvalid = Boolean(from && to && from > to)

  const { data, error, loading, reload } = useApiQuery<PagedResult<AuditTrailEntry>>(
    rangeInvalid ? null : buildPath('/audit-trail', { page, pageSize: AUDIT_PAGE_SIZE, operation, from, to }),
  )

  // Los eventos solo traen ids: los catálogos dan el código y nombre de lo que se tocó.
  const accounts = useApiCatalog<Account>('/accounts')
  const costCenters = useApiCatalog<CostCenter>('/cost-centers')
  const parties = useApiCatalog<Party>('/parties')
  const voucherTypes = useApiCatalog<VoucherType>('/voucher-types')
  const names = useMemo(
    () => ({
      account: byId(accounts.items),
      costCenter: byId(costCenters.items),
      party: byId(parties.items),
      voucherType: byId(voucherTypes.items),
      period: new Map(periods.map((p) => [p.publicId, p.name])),
    }),
    [accounts.items, costCenters.items, parties.items, voucherTypes.items, periods],
  )

  const subject = (e: AuditTrailEntry) => {
    if (e.journalEntryPublicId) {
      return (
        <Link to={`/polizas/${e.journalEntryPublicId}`} className="text-link underline-offset-2 hover:underline">
          Ver {terms.entry.toLowerCase()}
        </Link>
      )
    }
    if (e.accountingPeriodPublicId) return names.period.get(e.accountingPeriodPublicId) ?? 'Período'
    if (e.accountPublicId) return names.account.get(e.accountPublicId) ?? 'Cuenta'
    if (e.costCenterPublicId) return names.costCenter.get(e.costCenterPublicId) ?? terms.costCenter
    if (e.partyPublicId) return names.party.get(e.partyPublicId) ?? terms.thirdParty
    if (e.voucherTypePublicId) return names.voucherType.get(e.voucherTypePublicId) ?? terms.voucherType
    if (e.periodReopenRequestPublicId) return <span className="font-mono text-[11.5px] text-muted">Solicitud {e.periodReopenRequestPublicId.slice(0, 8)}</span>
    return '—'
  }

  return (
    <div className="grid content-start gap-5">
      <PageTitle section="Contabilidad" title="Auditoría" description="Quién hizo cada operación contable y cuándo. No se puede modificar." />

      <DataPanel
        toolbar={
          <>
            <Field id="audit-operation" label="Operación" className="w-56">
              <Select id="audit-operation" value={operation} onChange={(e) => setFilter('operation', e.target.value)}>
                <option value="">Todas</option>
                {Object.entries(auditOperationLabels(terms)).map(([value, label]) => (
                  <option key={value} value={value}>
                    {label}
                  </option>
                ))}
              </Select>
            </Field>
            <Field id="audit-from" label="Desde" className="w-40">
              <Input id="audit-from" type="date" value={from} onChange={(e) => setFilter('from', e.target.value)} />
            </Field>
            <Field
              id="audit-to"
              label="Hasta"
              className="w-40"
              tone={rangeInvalid ? 'error' : 'default'}
              help={rangeInvalid ? '"Hasta" es anterior a "Desde".' : undefined}
            >
              <Input id="audit-to" type="date" value={to} invalid={rangeInvalid} onChange={(e) => setFilter('to', e.target.value)} />
            </Field>
          </>
        }
        footer={
          data && data.totalPages > 1 ? (
            <Pagination page={data.page} pageCount={data.totalPages} totalLabel={`${data.totalItems} eventos`} onChange={setPage} />
          ) : undefined
        }
      >
        <QueryBoundary loading={loading && !data} error={error} onRetry={reload}>
          <Table
            columns={[
              { key: 'when', header: 'Fecha y hora', render: (e) => <span className="tabular-nums">{formatDateTime(e.occurredAt)}</span> },
              { key: 'operation', header: 'Operación', render: (e) => auditOperationLabels(terms)[e.operation] ?? e.operation },
              { key: 'actor', header: 'Usuario', render: (e) => actorLabel(e.actor, currentUser) },
              { key: 'subject', header: 'Sobre', render: subject },
              { key: 'notes', header: 'Notas', render: (e) => <span className="whitespace-normal text-muted">{e.notes ?? '—'}</span> },
            ]}
            rows={data?.items ?? []}
            rowKey={(e) => e.publicId}
            empty="No hay eventos con estos filtros."
          />
        </QueryBoundary>
      </DataPanel>
    </div>
  )
}
