import { Building2, ChevronRight } from 'lucide-react'
import { useNavigate } from 'react-router'
import { AuthLayout } from '../../auth/components/auth-layout'
import { useAuth } from '../../auth/hooks/use-auth'
import { Badge } from '../../ui/components/badge'
import { Button } from '../../ui/components/button'
import { EmptyState } from '../../ui/components/empty-state'
import { ROLE_LABELS } from '../constants/role-labels'

export const SelectCompanyPage = () => {
  const { memberships, selectCompany, logout } = useAuth()
  const navigate = useNavigate()

  const onLogout = async () => {
    await logout()
    navigate('/login', { replace: true })
  }

  if (memberships.length === 0) {
    return (
      <div className="grid min-h-screen place-items-center bg-bg p-4.5">
        <div className="w-full max-w-200">
          <EmptyState
            icon={<Building2 className="size-5" aria-hidden />}
            title="No tienes empresas asignadas"
            description="Tu usuario no tiene una membresía activa en ninguna empresa."
            items={['Pide a un administrador de la empresa que te agregue.', 'Después vuelve a iniciar sesión.']}
            actions={
              <Button size="md" variant="secondary" onClick={onLogout}>
                Cerrar sesión
              </Button>
            }
          />
        </div>
      </div>
    )
  }

  const onSelect = (companyPublicId: string) => {
    selectCompany(companyPublicId)
    navigate('/panel', { replace: true })
  }

  return (
    <AuthLayout title="Elige una empresa" description="Tus datos contables se muestran por empresa.">
      <ul className="grid gap-2">
        {memberships.map((membership) => (
          <li key={membership.companyPublicId}>
            <button
              type="button"
              onClick={() => onSelect(membership.companyPublicId)}
              className="flex w-full items-center gap-3 rounded border border-line bg-surface px-3.5 py-3 text-left hover:border-primary focus-visible:outline-2 focus-visible:outline-primary"
            >
              <Building2 className="size-4 text-muted" aria-hidden />
              <span className="min-w-0 flex-1 truncate text-sm font-medium text-text">{membership.companyName}</span>
              <Badge>{ROLE_LABELS[membership.role]}</Badge>
              <ChevronRight className="size-4 text-faint" aria-hidden />
            </button>
          </li>
        ))}
      </ul>
    </AuthLayout>
  )
}
