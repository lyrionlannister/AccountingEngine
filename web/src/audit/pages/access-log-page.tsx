import { useAuth } from '../../auth/hooks/use-auth'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { isAdmin } from '../../companies/utils/role-permissions'
import { formatDateTime } from '../../accounting/utils/formatters'
import { DataPanel } from '../../layout/components/data-panel'
import { PageTitle } from '../../layout/components/page-title'
import { QueryBoundary } from '../../layout/components/query-boundary'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import { useQueryParams } from '../../lib/hooks/use-query-params'
import type { PagedResult } from '../../lib/types/paged-result'
import { buildPath } from '../../lib/utils/build-path'
import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import { Pagination } from '../../ui/components/pagination'
import { Select } from '../../ui/components/select'
import { Table } from '../../ui/components/table'
import { Tabs } from '../../ui/components/tabs'
import { SYSTEM_AUDIT_LABELS, SYSTEM_AUDIT_PAGE_SIZE } from '../constants/system-audit-labels'
import type { SystemAuditEntry } from '../types/system-audit'

/** Ingresos, cambios de acceso y de seguridad: los propios y, para un administrador, los de la empresa. */
export const AccessLogPage = () => {
  const { activeCompany } = useAuth()
  const { company } = useActiveCompany()
  const { get, page, setFilter, setPage } = useQueryParams()
  const admin = isAdmin(activeCompany)
  const ofCompany = admin && get('ver') === 'empresa'
  const type = get('type')
  const from = get('from')
  const to = get('to')
  const rangeInvalid = Boolean(from && to && from > to)

  const { data, error, loading, reload } = useApiQuery<PagedResult<SystemAuditEntry>>(
    rangeInvalid ? null : buildPath(ofCompany ? '/system-audit' : '/audit/system/mine', { page, pageSize: SYSTEM_AUDIT_PAGE_SIZE, type, from, to }),
    { global: !ofCompany },
  )

  return (
    <div className="grid content-start gap-5">
      <PageTitle section="Cierre y control" title="Accesos" description="Ingresos y cambios de seguridad. No se puede modificar." />

      {admin && (
        <Tabs
          tabs={[
            { key: 'mios', label: 'Mi actividad' },
            { key: 'empresa', label: 'De la empresa' },
          ]}
          value={ofCompany ? 'empresa' : 'mios'}
          onChange={(key) => setFilter('ver', key === 'empresa' ? key : '')}
        />
      )}

      <DataPanel
        toolbar={
          <>
            <Field id="access-type" label="Evento" className="w-full md:w-64">
              <Select id="access-type" value={type} onChange={(e) => setFilter('type', e.target.value)}>
                <option value="">Todos</option>
                {Object.entries(SYSTEM_AUDIT_LABELS).map(([value, label]) => (
                  <option key={value} value={value}>
                    {label}
                  </option>
                ))}
              </Select>
            </Field>
            <Field id="access-from" label="Desde" className="w-40">
              <Input id="access-from" type="date" value={from} onChange={(e) => setFilter('from', e.target.value)} />
            </Field>
            <Field
              id="access-to"
              label="Hasta"
              className="w-40"
              tone={rangeInvalid ? 'error' : 'default'}
              help={rangeInvalid ? '"Hasta" es anterior a "Desde".' : undefined}
            >
              <Input id="access-to" type="date" value={to} invalid={rangeInvalid} onChange={(e) => setFilter('to', e.target.value)} />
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
              { key: 'when', header: 'Fecha y hora', render: (e) => <span className="tabular-nums">{formatDateTime(e.occurredAt, company?.countryCode)}</span> },
              { key: 'type', header: 'Evento', render: (e) => SYSTEM_AUDIT_LABELS[e.type] ?? e.type },
              { key: 'actor', header: 'Quién', render: (e) => e.actorEmail ?? '—' },
              { key: 'subject', header: 'Sobre', render: (e) => (e.subjectEmail && e.subjectEmail !== e.actorEmail ? e.subjectEmail : '—') },
              { key: 'company', header: 'Empresa', render: (e) => e.companyName ?? '—' },
              { key: 'ip', header: 'Dirección IP', render: (e) => <span className="font-mono text-[11.5px]">{e.ip ?? '—'}</span> },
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
