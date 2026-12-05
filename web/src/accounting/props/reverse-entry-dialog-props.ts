import type { JournalEntryDetail } from '../types/journal-entry'

export type ReverseEntryDialogProps = {
  entry: JournalEntryDetail
  open: boolean
  onClose: () => void
}
