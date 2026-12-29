import { ArrowLeftRight, Building2, LogOut, Menu, Monitor, Moon, Plus, Settings, Sun, UserRound } from 'lucide-react'
import { GlobalSearch } from '../../accounting/components/global-search'
import { PeriodSwitcher } from '../../accounting/components/period-switcher'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { CreateCompanyDialog } from '../../companies/components/create-company-dialog'
import { canPostEntries, isAdmin } from '../../companies/utils/role-permissions'
import { useState } from 'react'
import { useNavigate } from 'react-router'
import { Button } from '../../ui/components/button'
import { DropdownMenu } from '../../ui/components/dropdown-menu'
import { THEME_LABELS } from '../../ui/constants/theme'
import { useSidebar } from '../../ui/hooks/use-sidebar'
import { useTheme } from '../../ui/hooks/use-theme'
import { useAuth } from '../../auth/hooks/use-auth'
import { NotificationBell } from '../../notifications/components/notification-bell'
import type { DropdownMenuItem } from '../../ui/types/dropdown-menu'

export const AppHeader = () => {
  const { toggleMobileSidebar } = useSidebar()
  const { logout, activeCompany, memberships, clearActiveCompany } = useAuth()
  const { terms } = useActiveCompany()
  const navigate = useNavigate()
  const { theme, changeTheme } = useTheme()
  const [creatingCompany, setCreatingCompany] = useState(false)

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
    ...(isAdmin(activeCompany)
      ? [{ label: 'Nueva empresa', icon: <Building2 className="size-4" aria-hidden />, onSelect: () => setCreatingCompany(true) }]
      : []),
    { label: 'Ajustes', icon: <Settings className="size-4" aria-hidden />, onSelect: () => navigate('/cuenta') },
    'divider',
    { label: THEME_LABELS.light, icon: <Sun className="size-4" aria-hidden />, checked: theme === 'light', onSelect: () => changeTheme('light') },
    { label: THEME_LABELS.dark, icon: <Moon className="size-4" aria-hidden />, checked: theme === 'dark', onSelect: () => changeTheme('dark') },
    { label: THEME_LABELS.system, icon: <Monitor className="size-4" aria-hidden />, checked: theme === 'system', onSelect: () => changeTheme('system') },
    'divider',
    { label: 'Cerrar sesión', icon: <LogOut className="size-4" aria-hidden />, danger: true, onSelect: onLogout },
  ]

  return (
    <header className="flex items-center gap-3 border-b border-line bg-surface px-4.5 py-3 md:px-7">
      <Button size="md" iconOnly variant="ghost" aria-label="Abrir menú" className="md:hidden" onClick={toggleMobileSidebar}>
        <Menu className="size-4.5" aria-hidden />
      </Button>

      {activeCompany && (
        <span className="flex min-w-0 items-center gap-1.5 text-sm font-medium text-text">
          <Building2 className="size-4 shrink-0 text-muted" aria-hidden />
          <span className="truncate">{activeCompany.companyName}</span>
        </span>
      )}

      <div className="ml-auto flex items-center gap-2">
        <GlobalSearch />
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

        <NotificationBell />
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
      {creatingCompany && activeCompany && (
        <CreateCompanyDialog basedOnCompanyPublicId={activeCompany.companyPublicId} onClose={() => setCreatingCompany(false)} />
      )}
    </header>
  )
}
