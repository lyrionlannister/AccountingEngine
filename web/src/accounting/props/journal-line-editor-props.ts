import type { ComboboxOption } from '../../ui/types/combobox'
import type { Account } from '../types/account'
import type { DraftLine } from '../types/journal-draft'

export type JournalLineEditorProps = {
  index: number
  line: DraftLine
  /** Cuentas que admiten movimientos, para saber qué exige la cuenta elegida. */
  accounts: Account[]
  accountOptions: ComboboxOption[]
  costCenterOptions: ComboboxOption[]
  partyOptions: ComboboxOption[]
  canRemove: boolean
  onChange: (line: DraftLine) => void
  onRemove: () => void
}
