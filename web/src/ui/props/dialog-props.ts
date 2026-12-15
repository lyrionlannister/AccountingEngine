import type { ReactNode } from 'react'

export type DialogProps = {
  open: boolean
  onClose: () => void
  title: ReactNode
  description?: ReactNode
  children?: ReactNode
  footer?: ReactNode
  /** false: no se cierra con Escape, clic fuera ni botón de cerrar (la decisión está en el pie). Por defecto true. */
  dismissible?: boolean
}
