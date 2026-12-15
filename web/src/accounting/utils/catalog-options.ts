import type { ComboboxOption } from '../../ui/types/combobox'

/** Opciones de un catálogo con código y nombre, como se muestran en los selectores: "1105 · Caja". */
export const catalogOptions = (items: { publicId: string; code: string; name: string }[]): ComboboxOption[] =>
  items.map((i) => ({ value: i.publicId, label: `${i.code} · ${i.name}` }))
