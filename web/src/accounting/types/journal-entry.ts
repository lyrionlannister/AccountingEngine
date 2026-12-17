export type JournalEntryStatus = 'Draft' | 'Posted' | 'Voided'

export type JournalEntryLine = {
  accountPublicId: string
  accountCode: string
  accountName: string
  costCenterPublicId: string | null
  partyPublicId: string | null
  currencyCode: string
  debitAmount: number
  creditAmount: number
  description: string | null
}

export type JournalEntryDetail = {
  publicId: string
  voucherTypePublicId: string
  voucherTypeCode: string
  accountingPeriodPublicId: string
  accountingPeriodName: string
  entryDate: string
  sequenceNumber: number | null
  status: JournalEntryStatus
  description: string
  sourceModule: string | null
  sourceReference: string | null
  reversalOfEntryPublicId: string | null
  postedAt: string | null
  postedBy: string | null
  lines: JournalEntryLine[]
}

export type JournalEntryListItem = {
  publicId: string
  voucherTypeCode: string
  entryDate: string
  sequenceNumber: number | null
  status: JournalEntryStatus
  description: string
  sourceModule: string | null
  sourceReference: string | null
  totalAmount?: number | null
  currencyCode?: string | null
}
