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
  /** Solo con tipos de comprobante de numeración manual: el folio que captura el usuario. */
  sequenceNumber?: number
}

/** Guardar un borrador: puede quedar desbalanceado y sin consecutivo; se asigna al contabilizar. */
export type SaveJournalEntryDraftBody = Omit<PostJournalEntryBody, 'sequenceNumber'>

/** Contabilizar un borrador: el consecutivo solo va con numeración manual. */
export type PostJournalEntryDraftBody = {
  sequenceNumber?: number
}

export type ReverseJournalEntryBody = {
  entryDate: string
  description: string
}

export type JournalEntryWriteResult = {
  publicId: string
  sequenceNumber: number | null
  status: 'Draft' | 'Posted' | 'Voided'
  postedAt: string | null
}
