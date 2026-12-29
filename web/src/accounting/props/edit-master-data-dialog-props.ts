import type { MasterDataRow, MasterDataTab } from '../types/master-data'

export type EditMasterDataDialogProps = {
  kind: MasterDataTab
  row: MasterDataRow
  onClose: () => void
  onSaved: () => void
}
