import type { AccountingPeriod } from '../types/period'

export type CreatePeriodDialogProps = {
  periods: AccountingPeriod[]
  onClose: () => void
  onCreated: (period: AccountingPeriod) => void
}
