import { useState } from 'react'
import { Plus } from 'lucide-react'
import { useAuth } from '../../auth/hooks/use-auth'
import { isAdmin } from '../../companies/utils/role-permissions'
import { DataPanel } from '../../layout/components/data-panel'
import { PageTitle } from '../../layout/components/page-title'
import { QueryBoundary } from '../../layout/components/query-boundary'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import { useQueryParams } from '../../lib/hooks/use-query-params'
import type { PagedResult } from '../../lib/types/paged-result'
import { buildPath } from '../../lib/utils/build-path'
import { Badge } from '../../ui/components/badge'
import { Button } from '../../ui/components/button'
import { Field } from '../../ui/components/field'
import { Pagination } from '../../ui/components/pagination'
import { Select } from '../../ui/components/select'
import { Table } from '../../ui/components/table'
import { CreateAccountDialog } from '../components/create-account-dialog'
import { ACCOUNT_NATURE_LABELS, ACCOUNT_TYPE_LABELS } from '../constants/account-labels'
import { ACCOUNTS_PAGE_SIZE } from '../constants/page-sizes'
import type { Account } from '../types/account'

export const AccountsPage = () => {
  const { get, page, setFilter, setPage } = useQueryParams()
  const nature = get('nature')
  const type = get('type')
  const isActive = get('isActive')
  const { activeCompany } = useAuth()
  const admin = isAdmin(activeCompany)
  const [creating, setCreating] = useState(false)

  const { data, error, loading, reload } = useApiQuery<PagedResult<Account>>(
    buildPath('/accounts', { page, pageSize: ACCOUNTS_PAGE_SIZE, nature, type, isActive }),
  )

  return (
    <div className="grid content-start gap-5">
      <PageTitle
        section="Contabilidad"
        title="Catálogo de cuentas"
        description="Cuentas de la empresa, ordenadas por código."
        actions={
          admin ? (
            <Button size="md" variant="primary" onClick={() => setCreating(true)}>
              <Plus className="size-3.5" aria-hidden />
              Nueva cuenta
            </Button>
          ) : undefined
        }
      />

      <DataPanel
        toolbar={
          <>
            <Field id="accounts-nature" label="Naturaleza" className="w-40">
              <Select id="accounts-nature" value={nature} onChange={(e) => setFilter('nature', e.target.value)}>
                <option value="">Todas</option>
                {Object.entries(ACCOUNT_NATURE_LABELS).map(([value, label]) => (
                  <option key={value} value={value}>
                    {label}
                  </option>
                ))}
              </Select>
            </Field>
            <Field id="accounts-type" label="Tipo" className="w-40">
              <Select id="accounts-type" value={type} onChange={(e) => setFilter('type', e.target.value)}>
                <option value="">Todos</option>
                {Object.entries(ACCOUNT_TYPE_LABELS).map(([value, label]) => (
                  <option key={value} value={value}>
                    {label}
                  </option>
                ))}
              </Select>
            </Field>
            <Field id="accounts-active" label="Estado" className="w-36">
              <Select id="accounts-active" value={isActive} onChange={(e) => setFilter('isActive', e.target.value)}>
                <option value="">Todas</option>
                <option value="true">Activas</option>
                <option value="false">Inactivas</option>
              </Select>
            </Field>
          </>
        }
        footer={
          data && data.totalPages > 1 ? (
            <Pagination page={data.page} pageCount={data.totalPages} totalLabel={`${data.totalItems} cuentas`} onChange={setPage} />
          ) : undefined
        }
      >
        <QueryBoundary loading={loading && !data} error={error} onRetry={reload}>
          <Table
            columns={[
              { key: 'code', header: 'Código', render: (a) => <span className="font-mono tabular-nums">{a.code}</span> },
              { key: 'name', header: 'Nombre', render: (a) => a.name },
              { key: 'nature', header: 'Naturaleza', render: (a) => ACCOUNT_NATURE_LABELS[a.nature] },
              { key: 'type', header: 'Tipo', render: (a) => ACCOUNT_TYPE_LABELS[a.type] },
              { key: 'posting', header: 'Movimientos', render: (a) => (a.allowsPosting ? 'Admite' : 'Agrupación') },
              {
                key: 'active',
                header: 'Estado',
                render: (a) => <Badge tone={a.isActive ? 'success' : 'neutral'}>{a.isActive ? 'Activa' : 'Inactiva'}</Badge>,
              },
            ]}
            rows={data?.items ?? []}
            rowKey={(a) => a.publicId}
            empty="No hay cuentas con estos filtros."
          />
        </QueryBoundary>
      </DataPanel>

      {creating && (
        <CreateAccountDialog
          onClose={() => setCreating(false)}
          onCreated={() => {
            setCreating(false)
            reload()
          }}
        />
      )}
    </div>
  )
}
