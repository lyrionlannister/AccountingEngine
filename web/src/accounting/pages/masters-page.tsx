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
import { Select } from '../../ui/components/select'
import { Pagination } from '../../ui/components/pagination'
import { Table } from '../../ui/components/table'
import { Tabs } from '../../ui/components/tabs'
import { CreateMasterDataDialog } from '../components/create-master-data-dialog'
import { MASTER_DATA_SINGULAR } from '../constants/master-data-labels'
import { MASTER_DATA_TABS, NUMBERING_MODE_LABELS } from '../constants/master-data-tabs'
import { MASTER_DATA_PAGE_SIZE } from '../constants/page-sizes'
import type { MasterDataRow, MasterDataTab } from '../types/master-data'

export const MastersPage = () => {
  const { get, page, setFilter, setPage } = useQueryParams()
  const { activeCompany } = useAuth()
  const admin = isAdmin(activeCompany)
  const [creating, setCreating] = useState(false)
  const tab = (MASTER_DATA_TABS.some((t) => t.key === get('tab')) ? get('tab') : 'cost-centers') as MasterDataTab
  const isActive = get('isActive')

  const { data, error, loading, reload } = useApiQuery<PagedResult<MasterDataRow>>(
    buildPath(`/${tab}`, { page, pageSize: MASTER_DATA_PAGE_SIZE, isActive }),
  )
  const rows = Array.isArray(data?.items) ? data.items : []

  return (
    <div className="grid content-start gap-5">
      <PageTitle
        section="Contabilidad"
        title="Maestros"
        description="Catálogos de apoyo de la empresa."
        actions={
          admin ? (
            <Button size="md" variant="primary" onClick={() => setCreating(true)}>
              <Plus className="size-3.5" aria-hidden />
              {MASTER_DATA_SINGULAR[tab].new}
            </Button>
          ) : undefined
        }
      />

      <DataPanel
        toolbar={
          <>
            <Tabs tabs={MASTER_DATA_TABS} value={tab} onChange={(key) => setFilter('tab', key)} className="w-full" />
            <Field id="masters-active" label="Estado" className="w-36">
              <Select id="masters-active" value={isActive} onChange={(e) => setFilter('isActive', e.target.value)}>
                <option value="">Todos</option>
                <option value="true">Activos</option>
                <option value="false">Inactivos</option>
              </Select>
            </Field>
          </>
        }
        footer={
          data && data.totalPages > 1 ? (
            <Pagination page={data.page} pageCount={data.totalPages} totalLabel={`${data.totalItems} registros`} onChange={setPage} />
          ) : undefined
        }
      >
        <QueryBoundary loading={loading && !data} error={error} onRetry={reload}>
          <Table
            columns={[
              { key: 'code', header: 'Código', render: (r) => <span className="font-mono tabular-nums">{r.code}</span> },
              { key: 'name', header: 'Nombre', render: (r) => r.name },
              ...(tab === 'voucher-types'
                ? [{ key: 'mode', header: 'Numeración', render: (r: MasterDataRow) => (r.numberingMode ? NUMBERING_MODE_LABELS[r.numberingMode] : '—') }]
                : []),
              {
                key: 'active',
                header: 'Estado',
                render: (r) => <Badge tone={r.isActive ? 'success' : 'neutral'}>{r.isActive ? 'Activo' : 'Inactivo'}</Badge>,
              },
            ]}
            rows={rows}
            rowKey={(r) => r.publicId}
            empty="No hay registros."
          />
        </QueryBoundary>
      </DataPanel>

      {creating && (
        <CreateMasterDataDialog
          kind={tab}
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
