import { Link, useLocation, useNavigate } from 'react-router'
import { useAuth } from '../../auth/hooks/use-auth'
import { ROLE_LABELS } from '../../companies/constants/role-labels'
import { initials } from '../../companies/utils/initials'
import { useSidebar } from '../../ui/hooks/use-sidebar'
import { Logo } from '../../ui/components/logo'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { NAV_ITEMS } from '../constants/nav-items'
import { isNavPathActive } from '../utils/is-nav-path-active'
import { visibleNavItems } from '../utils/visible-nav-items'
import type { AppSidebarProps } from '../props/app-sidebar-props'

export const AppSidebar = ({ variant = 'rail' }: AppSidebarProps) => {
  const { company, terms } = useActiveCompany()
  const { activeCompany, memberships, clearActiveCompany } = useAuth()
  const navigate = useNavigate()
  const { isExpanded, isHovered, setIsHovered, closeMobileSidebar } = useSidebar()
  const { pathname } = useLocation()
  const items = visibleNavItems(NAV_ITEMS, activeCompany, company)
  const expanded = variant === 'drawer' || isExpanded || isHovered

  const onChangeCompany = () => {
    clearActiveCompany()
    navigate('/seleccionar-empresa', { replace: true })
  }

  return (
    <aside
      onMouseEnter={() => variant === 'rail' && setIsHovered(true)}
      onMouseLeave={() => variant === 'rail' && setIsHovered(false)}
      className={`flex h-full flex-col gap-5 overflow-y-auto [scrollbar-color:var(--side-muted)_transparent] border-r border-side-line bg-side px-3 py-4.5 text-side-text transition-[width] duration-200 ${
        expanded ? 'w-59' : 'w-18'
      }`}
    >
      <div className={`flex items-center gap-2.5 px-2 font-head text-[15px] ${expanded ? '' : 'justify-center'}`}>
        <Logo className="size-5.5 text-side-mark" />
        {expanded && <b className="font-bold">EsQuadra</b>}
      </div>

      {activeCompany && (
        <button
          type="button"
          title={memberships.length > 1 ? 'Cambiar empresa' : activeCompany.companyName}
          disabled={memberships.length <= 1}
          onClick={onChangeCompany}
          className={`grid gap-0.5 rounded border border-side-line px-2.5 py-2.5 text-left enabled:hover:bg-side-hover ${expanded ? '' : 'justify-items-center'}`}
        >
          {expanded ? (
            <>
              <b className="truncate text-[13px] font-semibold">{activeCompany.companyName}</b>
              <small className="font-mono text-[11px] text-side-muted">{ROLE_LABELS[activeCompany.role]}</small>
            </>
          ) : (
            <b className="text-[11px] font-semibold">{initials(activeCompany.companyName)}</b>
          )}
        </button>
      )}

      <nav aria-label="Módulos" className="grid gap-0.5">
        {items.map((item, index) => {
          const Icon = item.icon
          const active = isNavPathActive(pathname, item.to)
          return (
            <div key={item.key}>
              {items[index - 1]?.group !== item.group && expanded && (
                <div className={`px-2.5 pt-3.5 pb-1.5 font-mono text-[10.5px] tracking-wider text-side-muted uppercase ${item.zone ? 'text-zone-text' : ''}`}>
                  {item.group}
                </div>
              )}
              <Link
                to={item.to}
                onClick={closeMobileSidebar}
                title={item.term ? terms[item.term] : item.label}
                aria-current={active ? 'page' : undefined}
                className={`flex items-center gap-2.5 rounded px-2.5 py-1.75 text-[13px] no-underline ${
                  expanded ? '' : 'justify-center'
                } ${active ? 'bg-side-active font-medium text-side-active-text' : 'text-side-text hover:bg-side-hover'}`}
              >
                <Icon className="size-4 shrink-0" aria-hidden />
                {expanded && <span>{item.term ? terms[item.term] : item.label}</span>}
              </Link>
            </div>
          )
        })}
      </nav>

    </aside>
  )
}
