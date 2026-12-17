import type { Terminology } from '../../companies/types/terminology'
import type { BadgeTone } from '../../ui/types/badge'
import type { JournalEntryStatus } from '../types/journal-entry'

export const journalEntryStatusLabels = (terms: Terminology): Record<JournalEntryStatus, string> => ({
  Draft: 'Borrador',
  Posted: terms.postedStatus,
  Voided: terms.voidedStatus,
})

export const JOURNAL_ENTRY_STATUS_TONES: Record<JournalEntryStatus, BadgeTone> = {
  Draft: 'warning',
  Posted: 'success',
  Voided: 'neutral',
}
