import { useState } from 'react'
import { Plus } from 'lucide-react'
import { useAuth } from '../../auth/hooks/use-auth'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { isAdmin } from '../../companies/utils/role-permissions'
import { DataPanel } from '../../layout/components/data-panel'
import { PageTitle } from '../../layout/components/page-title'
import { QueryBoundary } from '../../layout/components/query-boundary'
import { useApiCatalog } from '../../lib/hooks/use-api-catalog'
import { useQueryParams } from '../../lib/hooks/use-query-params'
import { Badge } from '../../ui/components/badge'
import { Button } from '../../ui/components/button'
import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import { Select } from '../../ui/components/select'
import { matchesSearch } from '../../ui/utils/matches-search'
import { Pagination } from '../../ui/components/pagination'
import { Table } from '../../ui/components/table'
import { Tabs } from '../../ui/components/tabs'
import { ConfirmActionDialog } from '../components/confirm-action-dialog'
import { CreateMasterDataDialog } from '../components/create-master-data-dialog'
import { EditMasterDataDialog } from '../components/edit-master-data-dialog'
import { masterDataSingular } from '../constants/master-data-labels'
import { masterDataTabs, NUMBERING_MODE_LABELS } from '../constants/master-data-tabs'
import { MASTER_DATA_PAGE_SIZE } from '../constants/page-sizes'
import type { MasterDataRow, MasterDataTab } from '../types/master-data'
import { activateMasterData, deactivateMasterData } from '../utils/masters-api'

export const MastersPage = () => {
  const { get, page, setFilter, setPage } = useQueryParams()
  const { activeCompany } = useAuth()
  const { terms } = useActiveCompany()
  const admin = isAdmin(activeCompany)
  const [creating, setCreating] = useState(false)
  const [editing, setEditing] = useState<MasterDataRow | null>(null)
  const [toggling, setToggling] = useState<MasterDataRow | null>(null)
  const tab = (masterDataTabs(terms).some((t) => t.key === get('tab')) ? get('tab') : 'cost-centers') as MasterDataTab
  const isActive = get('isActive')

  const q = get('q')
  const { items, error, loading, reload, loadedAt } = useApiCatalog<MasterDataRow>(`/${tab}`, { isActive })
  const filtered = items.filter((r) => matchesSearch(q, r.code, r.name))
  const pageCount = Math.max(1, Math.ceil(filtered.length / MASTER_DATA_PAGE_SIZE))
  const currentPage = Math.min(page, pageCount)
  const rows = filtered.slice((currentPage - 1) * MASTER_DATA_PAGE_SIZE, currentPage * MASTER_DATA_PAGE_SIZE)

  return (
    <div className="grid content-start gap-5">
      <PageTitle
        section="Operación"
        title="Terceros y maestros"
        description="Catálogos de apoyo de la empresa."
        actions={
          admin ? (
            <Button size="md" variant="primary" onClick={() => setCreating(true)}>
              <Plus className="size-3.5" aria-hidden />
              {masterDataSingular(terms)[tab].new}
            </Button>
          ) : undefined
        }
      />

      <DataPanel
        toolbar={
          <>
            <Tabs tabs={masterDataTabs(terms)} value={tab} onChange={(key) => setFilter('tab', key)} className="w-full" />
            <Field id="masters-search" label="Buscar" className="min-w-48 flex-1">
              <Input id="masters-search" type="search" placeholder="Código o nombre" value={q} onChange={(e) => setFilter('q', e.target.value)} />
            </Field>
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
          pageCount > 1 ? (
            <Pagination page={currentPage} pageCount={pageCount} totalLabel={`${filtered.length} registros`} onChange={setPage} />
          ) : undefined
        }
      >
        <QueryBoundary loading={loading && loadedAt === null} error={error} onRetry={reload}>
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
              ...(admin
                ? [
                    {
                      key: 'actions',
                      header: '',
                      align: 'right' as const,
                      render: (r: MasterDataRow) => (
                        <span className="inline-flex gap-2">
                          <Button size="sm" aria-label={`Editar ${r.code}`} onClick={() => setEditing(r)}>
                            Editar
                          </Button>
                          <Button
                            size="sm"
                            variant={r.isActive ? 'danger-secondary' : 'secondary'}
                            aria-label={`${r.isActive ? 'Desactivar' : 'Activar'} ${r.code}`}
                            onClick={() => setToggling(r)}
                          >
                            {r.isActive ? 'Desactivar' : 'Activar'}
                          </Button>
                        </span>
                      ),
                    },
                  ]
                : []),
            ]}
            rows={rows}
            rowKey={(r) => r.publicId}
            empty="No hay registros."
          />
        </QueryBoundary>
      </DataPanel>

      {editing && (
        <EditMasterDataDialog
          kind={tab}
          row={editing}
          onClose={() => setEditing(null)}
          onSaved={() => {
            setEditing(null)
            reload()
          }}
        />
      )}

      {toggling && activeCompany && (
        <ConfirmActionDialog
          title={`${toggling.isActive ? 'Desactivar' : 'Activar'} ${toggling.code}`}
          description={
            toggling.isActive
              ? `«${toggling.name}» dejará de admitir movimientos nuevos. Su historia queda intacta y podrás reactivarlo. Si borradores vivos lo usan, no se podrá desactivar.`
              : `«${toggling.name}» volverá a admitir movimientos nuevos.`
          }
          confirmLabel={toggling.isActive ? 'Desactivar' : 'Activar'}
          onConfirm={async () => {
            if (toggling.isActive) await deactivateMasterData(activeCompany.companyPublicId, tab, toggling.publicId)
            else await activateMasterData(activeCompany.companyPublicId, tab, toggling.publicId)
          }}
          onClose={() => setToggling(null)}
          onDone={() => {
            setToggling(null)
            reload()
          }}
        />
      )}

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
