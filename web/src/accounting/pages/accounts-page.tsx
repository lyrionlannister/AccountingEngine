import { useMemo, useState } from 'react'
import { Plus, X } from 'lucide-react'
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
import { matchesSearch } from '../../ui/utils/matches-search'
import { Pagination } from '../../ui/components/pagination'
import { Select } from '../../ui/components/select'
import { Table } from '../../ui/components/table'
import { CreateAccountDialog } from '../components/create-account-dialog'
import { accountNatureLabels, accountTypeLabels } from '../constants/account-labels'
import { ACCOUNTS_PAGE_SIZE } from '../constants/page-sizes'
import type { Account } from '../types/account'

export const AccountsPage = () => {
  const { get, page, setFilter, setPage, clearFilters, hasFilters } = useQueryParams()
  const q = get('q')
  const nature = get('nature')
  const type = get('type')
  const isActive = get('isActive')
  const { activeCompany } = useAuth()
  const { terms } = useActiveCompany()
  const admin = isAdmin(activeCompany)
  const [creating, setCreating] = useState(false)

  // El catálogo completo con los filtros del API; la búsqueda por código o nombre y la paginación son locales, porque
  // el API no busca por texto.
  const { items, error, loading, reload, loadedAt } = useApiCatalog<Account>('/accounts', { nature, type, isActive })
  const depthOf = useMemo(() => {
    const byId = new Map(items.map((a) => [a.publicId, a]))
    const depth = (a: Account): number => (a.parentPublicId && byId.has(a.parentPublicId) ? depth(byId.get(a.parentPublicId)!) + 1 : 0)
    return new Map(items.map((a) => [a.publicId, depth(a)]))
  }, [items])
  const filtered = useMemo(
    () => items.filter((a) => matchesSearch(q, a.code, a.name)).sort((x, y) => x.code.localeCompare(y.code)),
    [items, q],
  )
  const pageCount = Math.max(1, Math.ceil(filtered.length / ACCOUNTS_PAGE_SIZE))
  const currentPage = Math.min(page, pageCount)
  const rows = filtered.slice((currentPage - 1) * ACCOUNTS_PAGE_SIZE, currentPage * ACCOUNTS_PAGE_SIZE)

  return (
    <div className="grid content-start gap-5">
      <PageTitle
        section="Contabilidad"
        title={terms.chartOfAccounts}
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
            <Field id="accounts-search" label="Buscar" className="min-w-48 flex-1">
              <Input
                id="accounts-search"
                type="search"
                placeholder="Código o nombre"
                value={q}
                onChange={(e) => setFilter('q', e.target.value)}
              />
            </Field>
            <Field id="accounts-nature" label="Naturaleza" className="w-40">
              <Select id="accounts-nature" value={nature} onChange={(e) => setFilter('nature', e.target.value)}>
                <option value="">Todas</option>
                {Object.entries(accountNatureLabels(terms)).map(([value, label]) => (
                  <option key={value} value={value}>
                    {label}
                  </option>
                ))}
              </Select>
            </Field>
            <Field id="accounts-type" label="Tipo" className="w-40">
              <Select id="accounts-type" value={type} onChange={(e) => setFilter('type', e.target.value)}>
                <option value="">Todos</option>
                {Object.entries(accountTypeLabels(terms)).map(([value, label]) => (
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
            {hasFilters() && (
              <Button size="md" variant="ghost" className="self-end" onClick={() => clearFilters()}>
                <X className="size-3.5" aria-hidden />
                Limpiar filtros
              </Button>
            )}
          </>
        }
        footer={
          loadedAt !== null && !error ? (
            pageCount > 1 ? (
              <Pagination page={currentPage} pageCount={pageCount} totalLabel={`${filtered.length} cuentas`} onChange={setPage} />
            ) : (
              <span className="text-[11.5px] text-muted">{filtered.length === 1 ? '1 cuenta' : `${filtered.length} cuentas`}</span>
            )
          ) : undefined
        }
      >
        <QueryBoundary loading={loading && loadedAt === null} error={error} onRetry={reload}>
          <Table
            columns={[
              { key: 'code', header: 'Código', render: (a) => <span className="font-mono tabular-nums">{a.code}</span> },
              { key: 'name', header: 'Nombre', render: (a) => <span style={{ paddingLeft: `${(depthOf.get(a.publicId) ?? 0) * 16}px` }}>{a.allowsPosting ? a.name : <strong>{a.name}</strong>}</span> },
              { key: 'nature', header: 'Naturaleza', render: (a) => accountNatureLabels(terms)[a.nature] },
              { key: 'type', header: 'Tipo', render: (a) => accountTypeLabels(terms)[a.type] },
              { key: 'posting', header: 'Movimientos', render: (a) => (a.allowsPosting ? 'Admite' : 'Agrupación') },
              {
                key: 'active',
                header: 'Estado',
                render: (a) => <Badge tone={a.isActive ? 'success' : 'neutral'}>{a.isActive ? 'Activa' : 'Inactiva'}</Badge>,
              },
            ]}
            rows={rows}
            rowKey={(a) => a.publicId}
            empty={q ? `Ninguna cuenta coincide con "${q}".` : 'No hay cuentas con estos filtros.'}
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
