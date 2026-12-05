import type { BadgeTone } from '../../ui/types/badge'
import type { JournalEntryStatus } from '../types/journal-entry'

export const JOURNAL_ENTRY_STATUS_LABELS: Record<JournalEntryStatus, string> = {
  Draft: 'Borrador',
  Posted: 'Contabilizada',
  Voided: 'Anulada',
}

export const JOURNAL_ENTRY_STATUS_TONES: Record<JournalEntryStatus, BadgeTone> = {
  Draft: 'warning',
  Posted: 'success',
  Voided: 'neutral',
}
