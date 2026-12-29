export type ConfirmActionDialogProps = {
  title: string
  description: string
  confirmLabel: string
  /** Acción a confirmar; si el API la rechaza, su mensaje se muestra en el diálogo. */
  onConfirm: () => Promise<void>
  onClose: () => void
  onDone: () => void
}
