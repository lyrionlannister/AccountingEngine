export type FiscalYearClosing = {
  publicId: string
  year: number
  retainedEarningsAccountPublicId: string
  retainedEarningsAccountCode: string
  accountingPeriodPublicId: string
  closedAt: string
  closedBy: string
  journalEntryPublicIds: string[]
}

export type CloseFiscalYearBody = {
  year: number
  retainedEarningsAccountPublicId: string
  voucherTypePublicId: string
}
