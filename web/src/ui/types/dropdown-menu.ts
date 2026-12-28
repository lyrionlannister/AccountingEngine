import type { ReactNode } from 'react'

export type DropdownMenuItem =
  | 'divider'
  | {
      label: string
      icon?: ReactNode
      kbd?: string
      danger?: boolean
      /** Definido, el elemento es una opción excluyente; `true` es la elegida. */
      checked?: boolean
      onSelect?: () => void
    }
