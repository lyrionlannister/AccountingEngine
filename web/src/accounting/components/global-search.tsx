import { useCallback, useEffect, useState } from 'react'
import { Search } from 'lucide-react'
import { Button } from '../../ui/components/button'
import { GlobalSearchDialog } from './global-search-dialog'

/**
 * Disparador del buscador global en el encabezado, con su atajo: Ctrl+K (⌘K en Mac) abre el modal desde
 * cualquier pantalla de la empresa, también mientras se escribe en otro campo. El botón visible deja la
 * búsqueda alcanzable con tacto y con teclado sin conocer el atajo.
 */
export const GlobalSearch = () => {
  const [open, setOpen] = useState(false)
  const close = useCallback(() => setOpen(false), [])

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && !e.altKey && e.key.toLowerCase() === 'k') {
        e.preventDefault()
        setOpen((wasOpen) => !wasOpen)
      }
    }
    document.addEventListener('keydown', onKey)
    return () => document.removeEventListener('keydown', onKey)
  }, [])

  return (
    <>
      <Button
        size="md"
        variant="ghost"
        aria-label="Buscar en la empresa (Ctrl+K)"
        aria-keyshortcuts="Control+k Meta+k"
        aria-haspopup="dialog"
        onClick={() => setOpen(true)}
      >
        <Search className="size-4.5" aria-hidden />
        <span className="hidden lg:inline">Buscar</span>
        <kbd aria-hidden className="hidden rounded border border-line px-1 text-[11px] text-muted lg:inline">
          Ctrl K
        </kbd>
      </Button>
      {open && <GlobalSearchDialog open={open} onClose={close} />}
    </>
  )
}
