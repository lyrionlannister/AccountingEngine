import { formatMoney } from '../../accounting/utils/formatters'
import { useAuth } from '../../auth/hooks/use-auth'
import { useSubmit } from '../../lib/hooks/use-submit'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Dialog } from '../../ui/components/dialog'
import type { InvoiceDialogProps } from '../props/invoicing-props'
import { emitInvoice } from '../utils/invoicing-api'

export const EmitInvoiceDialog = ({ invoice, onClose, onDone }: InvoiceDialogProps) => {
  const { activeCompany } = useAuth()
  const { submitting, error, run } = useSubmit()

  const emit = async () => {
    if (!activeCompany) return
    const updated = await run(() => emitInvoice(activeCompany.companyPublicId, invoice.publicId))
    if (updated) onDone(updated)
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title="Emitir factura"
      footer={
        <>
          <Button onClick={onClose}>Seguir revisando</Button>
          <Button variant="primary" loading={submitting} onClick={emit}>
            Emitir ante la DIAN
          </Button>
        </>
      }
    >
      {error && <Alert tone="error">{error}</Alert>}
      <p className="text-sm">
        Factura a <b>{invoice.receiverName}</b> por <b>{formatMoney(invoice.total, invoice.currencyCode, 'CO')}</b>. Una vez aceptada no se puede editar ni borrar:
        solo anular con una nota crédito.
      </p>
    </Dialog>
  )
}
