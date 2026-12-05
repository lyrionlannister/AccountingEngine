import type { Account } from '../types/account'
import type { CostCenter, Party } from '../types/catalogs'
import type { DraftLine } from '../types/journal-draft'

export type JournalLineEditorProps = {
  index: number
  line: DraftLine
  accounts: Account[]
  costCenters: CostCenter[]
  parties: Party[]
  canRemove: boolean
  onChange: (line: DraftLine) => void
  onRemove: () => void
}
