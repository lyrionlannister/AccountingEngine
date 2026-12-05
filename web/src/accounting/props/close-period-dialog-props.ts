import type { AccountingPeriod } from '../types/period'

export type ClosePeriodDialogProps = {
  period: AccountingPeriod
  onClose: () => void
  onClosed: () => void
}
