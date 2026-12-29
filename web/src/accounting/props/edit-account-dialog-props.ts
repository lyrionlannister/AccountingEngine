import type { Account } from '../types/account'

export type EditAccountDialogProps = {
  account: Account
  onClose: () => void
  onSaved: () => void
}
