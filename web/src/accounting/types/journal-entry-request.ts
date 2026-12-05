export type PostJournalEntryLineBody = {
  accountPublicId: string
  costCenterPublicId: string | null
  partyPublicId: string | null
  currencyCode: string
  debitAmount: number
  creditAmount: number
  description: string | null
}

export type PostJournalEntryBody = {
  voucherTypePublicId: string
  accountingPeriodPublicId: string
  entryDate: string
  description: string
  lines: PostJournalEntryLineBody[]
}

export type ReverseJournalEntryBody = {
  entryDate: string
  description: string
}

export type JournalEntryWriteResult = {
  publicId: string
}
