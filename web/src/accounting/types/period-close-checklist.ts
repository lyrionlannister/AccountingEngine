export type PeriodCloseChecklistStatus = 'Ok' | 'Warning' | 'Blocking'

export type PeriodCloseChecklistItem = {
  key: string
  status: PeriodCloseChecklistStatus
  count: number
  detail: string | null
}

export type PeriodCloseChecklist = {
  periodPublicId: string
  periodName: string
  periodStatus: string
  canClose: boolean
  items: PeriodCloseChecklistItem[]
}
