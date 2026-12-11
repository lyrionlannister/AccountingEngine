import { useId, useState } from 'react'
import type { KeyboardEvent } from 'react'
import { ChevronDown } from 'lucide-react'
import { COMBOBOX_VISIBLE_OPTIONS } from '../constants/combobox-limits'
import type { ComboboxProps } from '../props/combobox-props'
import { normalizeSearch } from '../utils/normalize-search'

/**
 * Selector con búsqueda para catálogos largos: se escribe parte del código o del nombre y se elige de la lista.
 * Todas las palabras escritas deben aparecer en la opción, sin importar mayúsculas ni acentos.
 */
export const Combobox = ({ id, options, value, onChange, placeholder, invalid = false, disabled = false, emptyText = 'Sin coincidencias', ...rest }: ComboboxProps) => {
  const autoId = useId()
  const inputId = id ?? `combobox-${autoId}`
  const listId = `${inputId}-list`
  const [open, setOpen] = useState(false)
  const [query, setQuery] = useState('')
  const [activeIndex, setActiveIndex] = useState(0)

  const selected = options.find((o) => o.value === value)
  const words = normalizeSearch(query).split(/\s+/).filter(Boolean)
  const matches = words.length === 0 ? options : options.filter((o) => words.every((w) => normalizeSearch(o.label).includes(w)))
  const visible = matches.slice(0, COMBOBOX_VISIBLE_OPTIONS)
  const active = Math.min(activeIndex, Math.max(0, visible.length - 1))

  const close = () => {
    setOpen(false)
    setQuery('')
    setActiveIndex(0)
  }

  const choose = (optionValue: string) => {
    onChange(optionValue)
    close()
  }

  const onKeyDown = (e: KeyboardEvent<HTMLInputElement>) => {
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
      e.preventDefault()
      if (!open) {
        setOpen(true)
        return
      }
      const step = e.key === 'ArrowDown' ? 1 : -1
      setActiveIndex(Math.min(Math.max(active + step, 0), Math.max(0, visible.length - 1)))
    } else if (e.key === 'Enter' && open) {
      e.preventDefault()
      if (visible[active]) choose(visible[active].value)
    } else if (e.key === 'Escape' && open) {
      e.preventDefault()
      close()
    }
  }

  return (
    <div className="relative">
      <input
        id={inputId}
        type="text"
        role="combobox"
        aria-label={rest['aria-label']}
        aria-expanded={open}
        aria-controls={listId}
        aria-autocomplete="list"
        aria-activedescendant={open && visible[active] ? `${listId}-${active}` : undefined}
        aria-invalid={invalid || undefined}
        autoComplete="off"
        disabled={disabled}
        placeholder={selected ? selected.label : placeholder}
        value={open ? query : (selected?.label ?? '')}
        onFocus={() => setOpen(true)}
        onClick={() => setOpen(true)}
        onBlur={close}
        onChange={(e) => {
          setQuery(e.target.value)
          setActiveIndex(0)
          setOpen(true)
        }}
        onKeyDown={onKeyDown}
        className={
          'min-h-8.5 w-full truncate rounded border bg-surface px-2.5 py-1.5 pr-7 font-body text-sm text-text ' +
          'placeholder:text-faint hover:border-faint focus:border-primary focus:outline-none focus:ring-[3px] focus:ring-ring ' +
          'disabled:cursor-not-allowed disabled:bg-bg disabled:text-faint ' +
          (invalid ? 'border-error focus:ring-error/25' : 'border-line')
        }
      />
      <ChevronDown className="pointer-events-none absolute top-1/2 right-2.5 size-3.5 -translate-y-1/2 text-muted" aria-hidden />
      {open && (
        <ul
          id={listId}
          role="listbox"
          aria-label={rest['aria-label']}
          className="absolute top-full right-0 left-0 z-20 mt-1 max-h-64 overflow-y-auto rounded-md border border-line bg-raised p-1 shadow-float"
        >
          {visible.map((option, index) => (
            <li
              key={option.value}
              id={`${listId}-${index}`}
              role="option"
              aria-selected={option.value === value}
              onMouseDown={(e) => e.preventDefault()}
              onMouseEnter={() => setActiveIndex(index)}
              onClick={() => choose(option.value)}
              className={
                'cursor-pointer truncate rounded-sm px-2.5 py-1.5 font-body text-sm ' +
                (index === active ? 'bg-row-hover text-text ' : 'text-text ') +
                (option.value === value ? 'font-semibold' : '')
              }
            >
              {option.label}
            </li>
          ))}
          {visible.length === 0 && <li className="px-2.5 py-1.5 text-[12.5px] text-muted">{emptyText}</li>}
          {matches.length > visible.length && (
            <li className="border-t border-line px-2.5 pt-1.5 pb-1 text-[11.5px] text-muted">
              {`Se muestran ${visible.length} de ${matches.length}. Escribe parte del código o del nombre para encontrar la que buscas.`}
            </li>
          )}
        </ul>
      )}
    </div>
  )
}
