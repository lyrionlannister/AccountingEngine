import type { Account } from '../types/account'
import type { DraftLine } from '../types/journal-draft'

export type OpeningLineEditorProps = {
  index: number
  line: DraftLine
  accounts: Account[]
  canRemove: boolean
  onChange: (line: DraftLine) => void
  onRemove: () => void
}
