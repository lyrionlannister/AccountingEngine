import { useState } from 'react'
import type { FormEvent } from 'react'
import { useAuth } from '../../auth/hooks/use-auth'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { useSubmit } from '../../lib/hooks/use-submit'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Dialog } from '../../ui/components/dialog'
import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import { Select } from '../../ui/components/select'
import { NUMBERING_MODE_LABELS } from '../constants/master-data-tabs'
import type { EditMasterDataDialogProps } from '../props/edit-master-data-dialog-props'
import { updateMasterData } from '../utils/masters-api'

/**
 * Edición de un centro de costo, tercero o tipo de comprobante. El código no se edita: identifica al
 * registro en los libros ya emitidos. En los tipos, la numeración queda fija si ya hay comprobantes
 * (el API lo rechaza con el motivo).
 */
export const EditMasterDataDialog = ({ kind, row, onClose, onSaved }: EditMasterDataDialogProps) => {
  const { activeCompany } = useAuth()
  const { terms } = useActiveCompany()
  const { submitting, error, fieldError, run } = useSubmit()
  const [name, setName] = useState(row.name)
  const [numberingMode, setNumberingMode] = useState<'Automatic' | 'Manual'>(row.numberingMode ?? 'Automatic')
  const isVoucherType = kind === 'voucher-types'
  const canSubmit = !submitting && Boolean(name.trim())

  const onSubmit = async (e: FormEvent) => {
    e.preventDefault()
    if (!canSubmit || !activeCompany) return
    const body = { name: name.trim(), ...(isVoucherType ? { numberingMode } : {}) }
    const saved = await run(() => updateMasterData(activeCompany.companyPublicId, kind, row.publicId, body))
    if (saved) onSaved()
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title={`Editar ${row.code}`}
      description="El código no se puede cambiar: identifica al registro en los libros ya emitidos."
      footer={
        <>
          <Button size="md" variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
          <Button size="md" variant="primary" type="submit" form="edit-master-data-form" loading={submitting} disabled={!canSubmit}>
            Guardar cambios
          </Button>
        </>
      }
    >
      <form id="edit-master-data-form" className="grid gap-3.5" onSubmit={onSubmit} noValidate>
        {error && <Alert tone="error">{error}</Alert>}
        <Field id="edit-master-name" label="Nombre" tone={fieldError('name') ? 'error' : 'default'} help={fieldError('name')}>
          <Input id="edit-master-name" maxLength={200} value={name} invalid={!!fieldError('name')} onChange={(e) => setName(e.target.value)} />
        </Field>
        {isVoucherType && (
          <Field
            id="edit-master-numbering"
            label="Numeración"
            help={`Si ya hay comprobantes de este tipo, la numeración no se puede cambiar. El ${terms.sequence.toLowerCase()} ${
              numberingMode === 'Automatic' ? 'se asigna solo al contabilizar.' : 'lo captura quien contabiliza.'
            }`}
          >
            <Select id="edit-master-numbering" value={numberingMode} onChange={(e) => setNumberingMode(e.target.value as 'Automatic' | 'Manual')}>
              {Object.entries(NUMBERING_MODE_LABELS).map(([value, label]) => (
                <option key={value} value={value}>
                  {label}
                </option>
              ))}
            </Select>
          </Field>
        )}
      </form>
    </Dialog>
  )
}
