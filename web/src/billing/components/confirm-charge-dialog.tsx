import { Button } from '../../ui/components/button'
import { Dialog } from '../../ui/components/dialog'
import type { ConfirmChargeDialogProps } from '../props/confirm-charge-dialog-props'
import { formatCop } from '../utils/billing-format'

export const ConfirmChargeDialog = ({ subscription, submitting, onClose, onConfirm }: ConfirmChargeDialogProps) => (
  <Dialog
    open
    onClose={onClose}
    title="Cobrar ahora"
    footer={
      <>
        <Button onClick={onClose}>Cancelar</Button>
        <Button variant="primary" loading={submitting} onClick={onConfirm}>
          Cobrar {formatCop(subscription.price)}
        </Button>
      </>
    }
  >
    <p className="text-sm">
      Se cobrará el plan {subscription.planName}
      {subscription.cardLastFour ? ` a la tarjeta terminada en ${subscription.cardLastFour}` : ''}.
    </p>
  </Dialog>
)
