import type { DraftLine } from '../types/journal-draft'

export const newDraftLine = (key: number): DraftLine => ({
  key,
  accountPublicId: '',
  costCenterPublicId: '',
  partyPublicId: '',
  debit: '',
  credit: '',
  description: '',
})
