import { useEffect, useRef, useState } from 'react'
import { Bell } from 'lucide-react'
import { Link, useNavigate } from 'react-router'
import { Button } from '../../ui/components/button'
import { useAuth } from '../../auth/hooks/use-auth'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { getJson, postJson } from '../../lib/http'
import { isUserActive } from '../../lib/utils/user-activity'
import { NOTIFICATION_CREATED_EVENT } from '../constants/notification-events'
import type { UserNotification } from '../types/notifications'
import { formatDateTime } from '../utils/notification-format'

/** Campana in-app: contador de no leídas, lista desplegable y marcar leídas. */
export const NotificationBell = () => {
  const { activeCompany } = useAuth()
  const { company } = useActiveCompany()
  const navigate = useNavigate()
  const [open, setOpen] = useState(false)
  const [items, setItems] = useState<UserNotification[]>([])
  const [unread, setUnread] = useState(0)
  const rootRef = useRef<HTMLDivElement>(null)

  const base = activeCompany ? `/companies/${activeCompany.companyPublicId}/notifications` : null

  useEffect(() => {
    if (!base) return
    let cancelled = false
    const load = () => {
      getJson<{ count: number }>(`${base}/unread-count`)
        .then((r) => { if (!cancelled) setUnread(r.count) })
        .catch(() => undefined)
      getJson<UserNotification[]>(`${base}?take=20`)
        .then((r) => { if (!cancelled) setItems(r) })
        .catch(() => undefined)
    }
    load()
    // En vivo: el hub avisa cuando nace una notificación de este usuario y la campana se refresca al
    // momento. El sondeo queda de respaldo por si el canal no está conectado.
    const onCreated = () => load()
    window.addEventListener(NOTIFICATION_CREATED_EVENT, onCreated)
    const timer = window.setInterval(() => { if (isUserActive()) load() }, 60_000)
    return () => {
      cancelled = true
      window.clearInterval(timer)
      window.removeEventListener(NOTIFICATION_CREATED_EVENT, onCreated)
    }
  }, [base])

  useEffect(() => {
    if (!open) return
    const onClick = (event: MouseEvent) => {
      if (!rootRef.current?.contains(event.target as Node)) setOpen(false)
    }
    const onKey = (event: KeyboardEvent) => { if (event.key === 'Escape') setOpen(false) }
    document.addEventListener('mousedown', onClick)
    document.addEventListener('keydown', onKey)
    return () => {
      document.removeEventListener('mousedown', onClick)
      document.removeEventListener('keydown', onKey)
    }
  }, [open])

  const markRead = async (item: UserNotification) => {
    if (!base) return
    if (!item.isRead) {
      await postJson(`${base}/${item.publicId}/read`).catch(() => undefined)
      setItems((prev) => prev.map((n) => (n.publicId === item.publicId ? { ...n, isRead: true } : n)))
      setUnread((n) => Math.max(0, n - 1))
    }
    setOpen(false)
    if (item.link) navigate(item.link)
  }

  const markAll = async () => {
    if (!base) return
    await postJson(`${base}/read-all`).catch(() => undefined)
    setItems((prev) => prev.map((n) => ({ ...n, isRead: true })))
    setUnread(0)
  }

  return (
    <div ref={rootRef} className="relative">
      <Button
        size="md"
        iconOnly
        variant="ghost"
        aria-label={unread > 0 ? `Notificaciones, ${unread} sin leer` : 'Notificaciones'}
        aria-expanded={open}
        onClick={() => setOpen((v) => !v)}
      >
        <Bell className="size-4.5" aria-hidden />
        {unread > 0 && (
          <span className="absolute -top-0.5 -right-0.5 grid min-w-4 place-items-center rounded-full bg-error px-1 text-[10px] font-semibold text-on-error">
            {unread > 99 ? '99+' : unread}
          </span>
        )}
      </Button>
      {open && (
        <div
          role="menu"
          aria-label="Notificaciones"
          className="absolute right-0 z-40 mt-2 w-[min(92vw,360px)] rounded-lg border border-line bg-surface shadow-lg"
        >
          <div className="flex items-center justify-between border-b border-line px-4 py-3">
            <b className="text-sm text-text">Notificaciones</b>
            <button type="button" className="text-xs text-muted hover:text-text" onClick={markAll}>
              Marcar todas leídas
            </button>
          </div>
          <ul className="max-h-[60vh] divide-y divide-line overflow-y-auto">
            {items.length === 0 && <li className="px-4 py-6 text-sm text-muted">No tienes notificaciones.</li>}
            {items.map((item) => (
              <li key={item.publicId}>
                <button
                  type="button"
                  role="menuitem"
                  className={`block w-full px-4 py-3 text-left hover:bg-row-hover ${item.isRead ? '' : 'bg-primary/12'}`}
                  onClick={() => void markRead(item)}
                >
                  <span className="block text-sm font-medium text-text">{item.title}</span>
                  {item.body && <span className="mt-0.5 block text-xs text-muted">{item.body}</span>}
                  <span className="mt-1 block text-[11px] text-muted">
                    {formatDateTime(item.createdAt, company?.countryCode)}
                  </span>
                </button>
              </li>
            ))}
          </ul>
          <div className="border-t border-line px-4 py-3">
            <Link to="/recordatorios" className="text-sm font-medium text-link" onClick={() => setOpen(false)}>
              Ver recordatorios
            </Link>
          </div>
        </div>
      )}
    </div>
  )
}
