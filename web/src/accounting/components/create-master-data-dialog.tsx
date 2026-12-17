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
import { masterDataSingular } from '../constants/master-data-labels'
import { NUMBERING_MODE_LABELS } from '../constants/master-data-tabs'
import type { CreateMasterDataDialogProps } from '../props/create-master-data-dialog-props'
import { createMasterData } from '../utils/masters-api'

/** Alta de un centro de costo, tercero o tipo de comprobante: código y nombre (y numeración, en los tipos). */
export const CreateMasterDataDialog = ({ kind, onClose, onCreated }: CreateMasterDataDialogProps) => {
  const { accessToken, activeCompany } = useAuth()
  const { terms } = useActiveCompany()
  const { submitting, error, fieldError, run } = useSubmit()
  const [code, setCode] = useState('')
  const [name, setName] = useState('')
  const [numberingMode, setNumberingMode] = useState<'Automatic' | 'Manual'>('Automatic')
  const isVoucherType = kind === 'voucher-types'
  const canSubmit = !submitting && Boolean(code.trim() && name.trim())

  const onSubmit = async (e: FormEvent) => {
    e.preventDefault()
    if (!canSubmit || !accessToken || !activeCompany) return
    const body = { code: code.trim(), name: name.trim(), ...(isVoucherType ? { numberingMode } : {}) }
    const created = await run(() => createMasterData(activeCompany.companyPublicId, kind, body, accessToken))
    if (created) onCreated()
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title={masterDataSingular(terms)[kind].title}
      description="El código no se puede repetir dentro de la empresa."
      footer={
        <>
          <Button size="md" variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
          <Button size="md" variant="primary" type="submit" form="master-data-form" loading={submitting} disabled={!canSubmit}>
            Guardar
          </Button>
        </>
      }
    >
      <form id="master-data-form" className="grid gap-3.5" onSubmit={onSubmit} noValidate>
        {error && <Alert tone="error">{error}</Alert>}
        <div className="grid grid-cols-1 gap-3 md:grid-cols-[10rem_minmax(0,1fr)]">
          <Field id="master-code" label="Código" tone={fieldError('code') ? 'error' : 'default'} help={fieldError('code')}>
            <Input id="master-code" mono maxLength={50} value={code} invalid={!!fieldError('code')} onChange={(e) => setCode(e.target.value)} />
          </Field>
          <Field id="master-name" label="Nombre" tone={fieldError('name') ? 'error' : 'default'} help={fieldError('name')}>
            <Input id="master-name" maxLength={200} value={name} invalid={!!fieldError('name')} onChange={(e) => setName(e.target.value)} />
          </Field>
        </div>
        {isVoucherType && (
          <Field
            id="master-numbering"
            label="Numeración"
            help={numberingMode === 'Automatic' ? `El ${terms.sequence.toLowerCase()} se asigna solo al contabilizar.` : `El ${terms.sequence.toLowerCase()} lo captura quien contabiliza.`}
          >
            <Select id="master-numbering" value={numberingMode} onChange={(e) => setNumberingMode(e.target.value as 'Automatic' | 'Manual')}>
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
