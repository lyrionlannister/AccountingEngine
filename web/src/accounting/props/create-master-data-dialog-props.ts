import type { MasterDataTab } from '../types/master-data'

export type CreateMasterDataDialogProps = {
  kind: MasterDataTab
  onClose: () => void
  onCreated: () => void
}
