import { useState } from 'react'
import { Plus } from 'lucide-react'
import { formatDateTime } from '../../accounting/utils/formatters'
import { useAuth } from '../../auth/hooks/use-auth'
import { DataPanel } from '../../layout/components/data-panel'
import { PageTitle } from '../../layout/components/page-title'
import { QueryBoundary } from '../../layout/components/query-boundary'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Table } from '../../ui/components/table'
import { AddMemberDialog } from '../components/add-member-dialog'
import { CompanyNameCard } from '../components/company-name-card'
import { ChangeRoleDialog } from '../components/change-role-dialog'
import { RevokeMemberDialog } from '../components/revoke-member-dialog'
import { MEMBER_ROLES } from '../constants/member-roles'
import { useActiveCompany } from '../hooks/use-active-company'
import type { CompanyMember } from '../types/company-member'
import { isAdmin } from '../utils/role-permissions'

/** Quién entra a la empresa y con qué rol. Solo la administra un Admin. */
export const MembersPage = () => {
  const { activeCompany, email } = useAuth()
  const { company } = useActiveCompany()
  const admin = isAdmin(activeCompany)
  const { data, error, loading, reload } = useApiQuery<CompanyMember[]>(admin ? '/memberships' : null)
  const [adding, setAdding] = useState(false)
  const [changing, setChanging] = useState<CompanyMember | null>(null)
  const [revoking, setRevoking] = useState<CompanyMember | null>(null)
  const [message, setMessage] = useState<string | null>(null)

  const finish = (text: string) => {
    setAdding(false)
    setChanging(null)
    setRevoking(null)
    setMessage(text)
    reload()
  }

  // El API no deja que un administrador se quite su propio acceso: no se ofrece.
  const isSelf = (member: CompanyMember) => member.email.toLowerCase() === email?.toLowerCase()

  return (
    <div className="grid content-start gap-5">
      <PageTitle
        section="Cuenta"
        title="Empresas y usuarios"
        description="Personas con acceso a esta empresa y su rol."
        actions={
          admin && (
            <Button variant="primary" onClick={() => setAdding(true)}>
              <Plus className="size-4" aria-hidden />
              Agregar miembro
            </Button>
          )
        }
      />
      <div role="status" className="empty:-mb-5">{message && <Alert tone="success">{message}</Alert>}</div>
      <CompanyNameCard />
      {!admin ? (
        <Alert tone="info">Solo un administrador de la empresa puede ver y cambiar a sus miembros.</Alert>
      ) : (
        <DataPanel>
          <QueryBoundary loading={loading && !data} error={error} onRetry={reload}>
            <Table
              columns={[
                { key: 'email', header: 'Correo', render: (m) => (isSelf(m) ? `${m.email} (tú)` : m.email) },
                { key: 'role', header: 'Rol', render: (m) => MEMBER_ROLES.find((r) => r.value === m.role)?.label ?? m.role },
                { key: 'granted', header: 'Desde', render: (m) => formatDateTime(m.grantedAt, company?.countryCode) },
                {
                  key: 'actions',
                  header: 'Acciones',
                  align: 'right',
                  render: (m) =>
                    isSelf(m) ? (
                      '—'
                    ) : (
                      <span className="inline-flex gap-2">
                        <Button size="sm" aria-label={`Cambiar rol de ${m.email}`} onClick={() => setChanging(m)}>
                          Cambiar rol
                        </Button>
                        <Button size="sm" variant="danger-secondary" aria-label={`Quitar acceso a ${m.email}`} onClick={() => setRevoking(m)}>
                          Quitar
                        </Button>
                      </span>
                    ),
                },
              ]}
              rows={data ?? []}
              rowKey={(m) => m.membershipPublicId}
              empty="Sin miembros."
            />
          </QueryBoundary>
        </DataPanel>
      )}
      {adding && <AddMemberDialog onClose={() => setAdding(false)} onAdded={(m) => finish(`${m.email} ya tiene acceso.`)} />}
      {changing && <ChangeRoleDialog member={changing} onClose={() => setChanging(null)} onSaved={finish} />}
      {revoking && <RevokeMemberDialog member={revoking} onClose={() => setRevoking(null)} onSaved={finish} />}
    </div>
  )
}
