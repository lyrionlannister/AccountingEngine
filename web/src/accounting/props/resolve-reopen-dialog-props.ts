import type { PendingReopenRequest } from '../types/audit-trail'

export type ResolveReopenDialogProps = {
  request: PendingReopenRequest
  approve: boolean
  requesterLabel: string
  onClose: () => void
  onResolved: () => void
}
