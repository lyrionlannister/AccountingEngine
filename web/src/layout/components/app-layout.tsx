import { useEffect } from 'react'
import { Outlet } from 'react-router'
import { useAuth } from '../../auth/hooks/use-auth'
import { SidebarProvider } from '../../ui/components/sidebar-provider'
import { useSidebar } from '../../ui/hooks/use-sidebar'
import { AppHeader } from './app-header'
import { AppSidebar } from './app-sidebar'
import { MobileTabBar } from './mobile-tab-bar'
import { CurrentPeriodProvider } from '../../accounting/components/current-period-provider'
import { ActiveCompanyProvider } from '../../companies/components/active-company-provider'

const LayoutContent = () => {
  const { isMobileOpen, closeMobileSidebar } = useSidebar()
  const { activeCompany } = useAuth()

  useEffect(() => {
    if (!isMobileOpen) return
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') closeMobileSidebar()
    }
    document.addEventListener('keydown', onKey)
    return () => document.removeEventListener('keydown', onKey)
  }, [isMobileOpen, closeMobileSidebar])

  return (
    <div className="flex h-screen overflow-hidden bg-bg">
      <div className="hidden md:block">
        <AppSidebar />
      </div>

      {isMobileOpen && (
        <div className="fixed inset-0 z-40 flex md:hidden">
          <div className="absolute inset-0 bg-scrim" onClick={closeMobileSidebar} aria-hidden />
          <div className="relative">
            <AppSidebar variant="drawer" />
          </div>
        </div>
      )}

      <div className="flex min-w-0 flex-1 flex-col overflow-hidden">
        <AppHeader />
        <div className="min-h-0 flex-1 overflow-y-auto">
          {/* La key remonta la pantalla al cambiar de empresa: no queda data de la anterior. */}
          <div key={activeCompany?.companyPublicId} className="grid min-h-full p-4.5 md:p-7">
            <Outlet />
          </div>
        </div>
        <MobileTabBar />
      </div>
    </div>
  )
}

export const AppLayout = () => {
  const { activeCompany } = useAuth()

  return (
    <SidebarProvider>
      {/* Proveedores por empresa: al cambiar de empresa no se arrastran su país ni su período. */}
      <ActiveCompanyProvider key={activeCompany?.companyPublicId}>
        <CurrentPeriodProvider>
          <LayoutContent />
        </CurrentPeriodProvider>
      </ActiveCompanyProvider>
    </SidebarProvider>
  )
}
