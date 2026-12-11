import type { ComboboxOption } from '../../ui/types/combobox'
import type { DraftLine } from '../types/journal-draft'

export type OpeningLineEditorProps = {
  index: number
  line: DraftLine
  accountOptions: ComboboxOption[]
  canRemove: boolean
  onChange: (line: DraftLine) => void
  onRemove: () => void
}
