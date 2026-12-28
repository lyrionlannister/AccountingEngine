import type { Subscription } from '../types/billing'

export type ConfirmChargeDialogProps = {
  subscription: Subscription
  submitting: boolean
  onClose: () => void
  onConfirm: () => void
}
