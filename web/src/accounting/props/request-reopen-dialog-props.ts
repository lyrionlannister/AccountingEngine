import type { AccountingPeriod } from '../types/period'

export type RequestReopenDialogProps = {
  period: AccountingPeriod
  onClose: () => void
  onRequested: () => void
}
