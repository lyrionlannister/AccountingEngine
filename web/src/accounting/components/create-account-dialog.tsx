import { useMemo, useState } from 'react'
import type { FormEvent } from 'react'
import { useAuth } from '../../auth/hooks/use-auth'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { useApiCatalog } from '../../lib/hooks/use-api-catalog'
import { useSubmit } from '../../lib/hooks/use-submit'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Checkbox } from '../../ui/components/checkbox'
import { Combobox } from '../../ui/components/combobox'
import { Dialog } from '../../ui/components/dialog'
import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import { Select } from '../../ui/components/select'
import { accountNatureLabels, accountTypeLabels, DEFAULT_NATURE_BY_TYPE } from '../constants/account-labels'
import type { CreateAccountDialogProps } from '../props/create-account-dialog-props'
import type { Account, AccountNature, AccountType } from '../types/account'
import { catalogOptions } from '../utils/catalog-options'
import { createAccount } from '../utils/masters-api'
import { CatalogLoadAlert } from './catalog-load-alert'

/**
 * Alta de una cuenta. Puede colgar de una cuenta de agrupación (las que no admiten movimientos); la naturaleza se
 * sugiere a partir del tipo, pero se puede cambiar (p. ej. una cuenta complementaria de activo es acreedora).
 */
export const CreateAccountDialog = ({ onClose, onCreated }: CreateAccountDialogProps) => {
  const { accessToken, activeCompany } = useAuth()
  const { terms } = useActiveCompany()
  const { submitting, error, fieldError, run } = useSubmit()
  const accounts = useApiCatalog<Account>('/accounts', { isActive: 'true' })
  const parentOptions = useMemo(() => catalogOptions(accounts.items.filter((a) => !a.allowsPosting)), [accounts.items])

  const [code, setCode] = useState('')
  const [name, setName] = useState('')
  const [type, setType] = useState<AccountType>('Asset')
  const [nature, setNature] = useState<AccountNature | ''>('')
  const [parentPublicId, setParentPublicId] = useState('')
  const [allowsPosting, setAllowsPosting] = useState(true)
  const [requiresCostCenter, setRequiresCostCenter] = useState(false)
  const [requiresParty, setRequiresParty] = useState(false)

  const effectiveNature = nature || DEFAULT_NATURE_BY_TYPE[type]
  const canSubmit = !submitting && Boolean(code.trim() && name.trim())

  const onSubmit = async (e: FormEvent) => {
    e.preventDefault()
    if (!canSubmit || !accessToken || !activeCompany) return
    const created = await run(() =>
      createAccount(
        activeCompany.companyPublicId,
        {
          code: code.trim(),
          name: name.trim(),
          nature: effectiveNature,
          type,
          parentPublicId: parentPublicId || null,
          allowsPosting,
          requiresCostCenter: allowsPosting && requiresCostCenter,
          requiresParty: allowsPosting && requiresParty,
        },
        accessToken,
      ),
    )
    if (created) onCreated()
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title="Alta de cuenta"
      description="El código no se puede repetir dentro de la empresa."
      footer={
        <>
          <Button size="md" variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
          <Button size="md" variant="primary" type="submit" form="account-form" loading={submitting} disabled={!canSubmit}>
            Guardar cuenta
          </Button>
        </>
      }
    >
      <form id="account-form" className="grid gap-3.5" onSubmit={onSubmit} noValidate>
        {error && <Alert tone="error">{error}</Alert>}
        <CatalogLoadAlert catalogs={[{ name: 'cuentas de agrupación', state: accounts }]} />
        <div className="grid grid-cols-1 gap-3 md:grid-cols-[10rem_minmax(0,1fr)]">
          <Field id="account-code" label="Código" tone={fieldError('code') ? 'error' : 'default'} help={fieldError('code')}>
            <Input id="account-code" mono maxLength={50} value={code} invalid={!!fieldError('code')} onChange={(e) => setCode(e.target.value)} />
          </Field>
          <Field id="account-name" label="Nombre" tone={fieldError('name') ? 'error' : 'default'} help={fieldError('name')}>
            <Input id="account-name" maxLength={200} value={name} invalid={!!fieldError('name')} onChange={(e) => setName(e.target.value)} />
          </Field>
        </div>
        <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
          <Field id="account-type" label="Tipo">
            <Select id="account-type" value={type} onChange={(e) => setType(e.target.value as AccountType)}>
              {Object.entries(accountTypeLabels(terms)).map(([value, label]) => (
                <option key={value} value={value}>
                  {label}
                </option>
              ))}
            </Select>
          </Field>
          <Field id="account-nature" label="Naturaleza" help={nature ? undefined : 'Sugerida según el tipo.'}>
            <Select id="account-nature" value={effectiveNature} onChange={(e) => setNature(e.target.value as AccountNature)}>
              {Object.entries(accountNatureLabels(terms)).map(([value, label]) => (
                <option key={value} value={value}>
                  {label}
                </option>
              ))}
            </Select>
          </Field>
        </div>
        <Field id="account-parent" label="Cuenta de agrupación" optional help="Solo se listan cuentas que no admiten movimientos.">
          <Combobox
            id="account-parent"
            aria-label="Cuenta de agrupación"
            placeholder="Sin agrupación (cuenta de primer nivel)"
            options={[{ value: '', label: 'Sin agrupación (cuenta de primer nivel)' }, ...parentOptions]}
            value={parentPublicId}
            onChange={setParentPublicId}
          />
        </Field>
        <div className="grid gap-2">
          <Checkbox checked={allowsPosting} onChange={(e) => setAllowsPosting(e.target.checked)}>
            Admite movimientos (si no, es una cuenta de agrupación)
          </Checkbox>
          <Checkbox checked={allowsPosting && requiresCostCenter} disabled={!allowsPosting} onChange={(e) => setRequiresCostCenter(e.target.checked)}>
            {`Exige ${terms.costCenter.toLowerCase()} en cada movimiento`}
          </Checkbox>
          <Checkbox checked={allowsPosting && requiresParty} disabled={!allowsPosting} onChange={(e) => setRequiresParty(e.target.checked)}>
            {`Exige ${terms.thirdParty.toLowerCase()} en cada movimiento`}
          </Checkbox>
        </div>
      </form>
    </Dialog>
  )
}
