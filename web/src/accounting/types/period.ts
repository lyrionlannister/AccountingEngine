export type PeriodStatus = 'Open' | 'Closed'

export type AccountingPeriod = {
  publicId: string
  name: string
  startDate: string
  endDate: string
  status: PeriodStatus
  closedAt: string | null
  closedBy: string | null
}
