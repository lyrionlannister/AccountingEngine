import { ArrowLeftRight, Building2, LogOut, Menu, Plus, Search, UserRound } from 'lucide-react'
import { PeriodSwitcher } from '../../accounting/components/period-switcher'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { canPostEntries } from '../../companies/utils/role-permissions'
import { useNavigate } from 'react-router'
import { Button } from '../../ui/components/button'
import { DropdownMenu } from '../../ui/components/dropdown-menu'
import { useSidebar } from '../../ui/hooks/use-sidebar'
import { useAuth } from '../../auth/hooks/use-auth'
import type { DropdownMenuItem } from '../../ui/types/dropdown-menu'

export const AppHeader = () => {
  const { toggleMobileSidebar } = useSidebar()
  const { logout, activeCompany, memberships, clearActiveCompany } = useAuth()
  const { terms } = useActiveCompany()
  const navigate = useNavigate()

  const onLogout = async () => {
    await logout()
    navigate('/login', { replace: true })
  }

  const onChangeCompany = () => {
    clearActiveCompany()
    navigate('/seleccionar-empresa', { replace: true })
  }

  const userMenuItems: DropdownMenuItem[] = [
    ...(memberships.length > 1
      ? [{ label: 'Cambiar empresa', icon: <ArrowLeftRight className="size-4" aria-hidden />, onSelect: onChangeCompany }]
      : []),
    { label: 'Cerrar sesión', icon: <LogOut className="size-4" aria-hidden />, danger: true, onSelect: onLogout },
  ]

  return (
    <header className="flex items-center gap-3 border-b border-line bg-surface px-4.5 py-3 md:px-7">
      <Button size="md" iconOnly variant="ghost" aria-label="Abrir menú" className="md:hidden" onClick={toggleMobileSidebar}>
        <Menu className="size-4.5" aria-hidden />
      </Button>

      <div className="hidden max-w-90 flex-1 items-center gap-2 rounded border border-line bg-bg px-2.5 py-1.75 text-muted md:flex">
        <Search className="size-3.5" aria-hidden />
        <span className="text-sm">Buscar póliza, cuenta o RFC</span>
        <kbd className="ml-auto rounded border border-line px-1.5 py-0.5 font-mono text-[10.5px]">⌘K</kbd>
      </div>

      {activeCompany && (
        <span className="flex min-w-0 items-center gap-1.5 text-sm font-medium text-text">
          <Building2 className="size-4 shrink-0 text-muted" aria-hidden />
          <span className="truncate">{activeCompany.companyName}</span>
        </span>
      )}

      <div className="ml-auto flex items-center gap-2">
        <span className="hidden md:inline-flex">
          <PeriodSwitcher />
        </span>
        {canPostEntries(activeCompany) && (
          <>
            <Button
              size="md"
              iconOnly
              variant="primary"
              aria-label={terms.newEntry}
              className="md:hidden"
              onClick={() => navigate('/polizas/nueva')}
            >
              <Plus className="size-4" aria-hidden />
            </Button>
            <span className="hidden md:inline-flex">
              <Button size="md" variant="primary" onClick={() => navigate('/polizas/nueva')}>
                <Plus className="size-4" aria-hidden />
                {terms.newEntry}
              </Button>
            </span>
          </>
        )}

        <DropdownMenu
          aria-label="Menú de usuario"
          trigger={
            <Button size="md" iconOnly variant="ghost" aria-label="Menú de usuario">
              <UserRound className="size-4.5" aria-hidden />
            </Button>
          }
          items={userMenuItems}
        />
      </div>
    </header>
  )
}
