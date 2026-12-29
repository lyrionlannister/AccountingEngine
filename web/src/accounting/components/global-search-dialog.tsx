import { useEffect, useId, useRef, useState, type KeyboardEvent as ReactKeyboardEvent } from 'react'
import { Search, X } from 'lucide-react'
import { useNavigate } from 'react-router'
import { Button } from '../../ui/components/button'
import { useGlobalSearch } from '../hooks/use-global-search'
import type { GlobalSearchDialogProps } from '../props/global-search-dialog-props'
import type { GlobalSearchItem } from '../types/global-search'

/**
 * Modal del buscador global (Ctrl+K): un campo con debounce y resultados agrupados por tipo
 * (comprobantes, PUC, terceros y facturas en Colombia). Se opera completo con teclado: flechas para
 * recorrer la lista aplanada entre grupos, Enter para abrir, Escape para cerrar y Tab atrapado dentro
 * del modal; al cerrar, el foco vuelve a donde estaba. El campo sigue el patrón combobox/listbox con
 * aria-activedescendant, así el lector de pantalla anuncia la opción activa sin mover el foco.
 */
export const GlobalSearchDialog = ({ open, onClose }: GlobalSearchDialogProps) => {
  const navigate = useNavigate()
  const titleId = useId()
  const inputId = useId()
  const listId = useId()
  const panelRef = useRef<HTMLDivElement>(null)
  const inputRef = useRef<HTMLInputElement>(null)
  const { query, setQuery, groups, items, loading, error, reload, empty, tooShort } =
    useGlobalSearch(open)

  // Cada lista nueva empieza en la primera opción: el índice guardado solo vale para su lista.
  const itemsKey = items.map((i) => i.key).join('|')
  const [active, setActive] = useState({ itemsKey, index: 0 })
  const activeIndex = active.itemsKey === itemsKey ? Math.min(active.index, Math.max(items.length - 1, 0)) : 0
  const setActiveIndex = (index: number) => setActive({ itemsKey, index })

  useEffect(() => {
    if (!open) return
    const previouslyFocused = document.activeElement as HTMLElement | null
    inputRef.current?.focus({ preventScroll: true })

    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') {
        e.preventDefault()
        onClose()
        return
      }
      if (e.key !== 'Tab' || !panelRef.current) return
      // Trampa de foco: Tab y Shift+Tab circulan solo entre los controles del modal.
      const focusable = panelRef.current.querySelectorAll<HTMLElement>(
        'input, button:not([disabled]):not([tabindex="-1"]), [href]',
      )
      if (focusable.length === 0) return
      const first = focusable[0]
      const last = focusable[focusable.length - 1]
      if (e.shiftKey && document.activeElement === first) {
        e.preventDefault()
        last.focus()
      } else if (!e.shiftKey && document.activeElement === last) {
        e.preventDefault()
        first.focus()
      }
    }
    document.addEventListener('keydown', onKey)
    return () => {
      document.removeEventListener('keydown', onKey)
      previouslyFocused?.focus?.({ preventScroll: true })
    }
  }, [open, onClose])

  if (!open) return null

  const openItem = (item: GlobalSearchItem | undefined) => {
    if (!item) return
    onClose()
    navigate(item.link)
  }

  const moveActive = (next: number) => {
    if (items.length === 0) return
    const clamped = Math.max(0, Math.min(next, items.length - 1))
    setActiveIndex(clamped)
    document
      .getElementById(`${listId}-${clamped}`)
      ?.scrollIntoView?.({ block: 'nearest' })
  }

  const onInputKeyDown = (e: ReactKeyboardEvent<HTMLInputElement>) => {
    if (e.key === 'ArrowDown') {
      e.preventDefault()
      moveActive(activeIndex + 1)
    } else if (e.key === 'ArrowUp') {
      e.preventDefault()
      moveActive(activeIndex - 1)
    } else if (e.key === 'Home' && items.length > 0) {
      e.preventDefault()
      moveActive(0)
    } else if (e.key === 'End' && items.length > 0) {
      e.preventDefault()
      moveActive(items.length - 1)
    } else if (e.key === 'Enter') {
      e.preventDefault()
      openItem(items[activeIndex])
    }
  }

  const groupOffsets = groups.map((_, groupIndex) =>
    groups.slice(0, groupIndex).reduce((total, g) => total + g.items.length, 0),
  )
  const statusText = loading
    ? 'Buscando…'
    : empty
      ? `Sin resultados para «${query.trim()}».`
      : items.length > 0
        ? `${items.length} ${items.length === 1 ? 'resultado' : 'resultados'}.`
        : ''

  return (
    <div
      className="fixed inset-0 z-50 flex items-start justify-center overflow-y-auto bg-scrim px-4 pt-18 pb-8"
      onClick={(e) => {
        if (e.target === e.currentTarget) onClose()
      }}
    >
      <div
        ref={panelRef}
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        className="grid w-160 max-w-full rounded-xl border border-line bg-raised shadow-float"
      >
        <h2 id={titleId} className="sr-only">
          Buscar en la empresa
        </h2>
        <div className="flex items-center gap-2 border-b border-line px-4 py-3">
          <Search className="size-4.5 shrink-0 text-muted" aria-hidden />
          <label htmlFor={inputId} className="sr-only">
            Buscar comprobantes, cuentas, terceros o facturas
          </label>
          <input
            ref={inputRef}
            id={inputId}
            type="search"
            role="combobox"
            aria-expanded={items.length > 0}
            aria-controls={listId}
            aria-activedescendant={items[activeIndex] ? `${listId}-${activeIndex}` : undefined}
            aria-autocomplete="list"
            autoComplete="off"
            maxLength={100}
            placeholder="Busca por número, código, nombre o descripción…"
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            onKeyDown={onInputKeyDown}
            className="min-h-11 w-full bg-transparent font-body text-sm text-text placeholder:text-faint focus:outline-none"
          />
          <Button size="sm" iconOnly variant="ghost" aria-label="Cerrar buscador" onClick={onClose}>
            <X className="size-4" aria-hidden />
          </Button>
        </div>

        <div role="status" aria-live="polite" className="sr-only">
          {statusText}
        </div>

        <div className="max-h-[55vh] overflow-y-auto px-2 py-2">
          {error ? (
            <div role="alert" className="grid gap-2 px-3 py-4 text-sm text-text">
              <p>{error.message}</p>
              <div>
                <Button size="sm" variant="secondary" onClick={reload}>
                  Reintentar
                </Button>
              </div>
            </div>
          ) : loading ? (
            <p className="px-3 py-4 text-sm text-muted">Buscando…</p>
          ) : empty ? (
            <p className="px-3 py-4 text-sm text-muted">
              Sin resultados para «{query.trim()}». Prueba con el número, el código o parte del nombre.
            </p>
          ) : items.length === 0 ? (
            <p className="px-3 py-4 text-sm text-muted">
              {tooShort
                ? 'Escribe al menos 2 caracteres para buscar.'
                : 'Escribe para buscar comprobantes, cuentas, terceros y facturas de la empresa.'}
            </p>
          ) : (
            <div id={listId} role="listbox" aria-label="Resultados de búsqueda">
              {groups.map((group, groupIndex) => (
                <div key={group.label} role="group" aria-label={group.label} className="py-1">
                  <p aria-hidden className="px-3 pt-2 pb-1 text-[11px] font-semibold tracking-wide text-muted uppercase">
                    {group.label}
                  </p>
                  {group.items.map((item, itemIndex) => {
                    const index = groupOffsets[groupIndex] + itemIndex
                    const isActive = index === activeIndex
                    return (
                      <button
                        key={item.key}
                        id={`${listId}-${index}`}
                        type="button"
                        role="option"
                        aria-selected={isActive}
                        tabIndex={-1}
                        onMouseEnter={() => setActiveIndex(index)}
                        onClick={() => openItem(item)}
                        className={`grid min-h-11 w-full gap-0.5 rounded-md px-3 py-2 text-left ${
                          isActive ? 'bg-surface text-text ring-1 ring-line' : 'text-text'
                        }`}
                      >
                        <span className="truncate text-sm font-medium">{item.title}</span>
                        <span className="truncate text-[12.5px] text-muted">{item.detail}</span>
                      </button>
                    )
                  })}
                </div>
              ))}
            </div>
          )}
        </div>

        <div className="flex items-center gap-4 rounded-b-xl border-t border-line bg-bg px-4 py-2.5 text-[11.5px] text-muted">
          <span>
            <kbd>↑</kbd> <kbd>↓</kbd> navegar
          </span>
          <span>
            <kbd>Enter</kbd> abrir
          </span>
          <span>
            <kbd>Esc</kbd> cerrar
          </span>
        </div>
      </div>
    </div>
  )
}
