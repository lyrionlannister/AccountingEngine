import type { ComboboxOption } from '../types/combobox'

export type ComboboxProps = {
  id?: string
  'aria-label'?: string
  options: ComboboxOption[]
  value: string
  onChange: (value: string) => void
  placeholder?: string
  invalid?: boolean
  disabled?: boolean
  /** Texto cuando la búsqueda no encuentra nada. */
  emptyText?: string
}
