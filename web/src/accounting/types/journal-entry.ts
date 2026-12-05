export type JournalEntryStatus = 'Draft' | 'Posted' | 'Voided'

export type JournalEntryListItem = {
  publicId: string
  voucherTypeCode: string
  entryDate: string
  sequenceNumber: number | null
  status: JournalEntryStatus
  description: string
  sourceModule: string | null
  sourceReference: string | null
}
