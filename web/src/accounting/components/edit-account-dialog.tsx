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
import { accountNatureLabels, accountTypeLabels } from '../constants/account-labels'
import type { EditAccountDialogProps } from '../props/edit-account-dialog-props'
import type { Account, AccountNature, AccountType } from '../types/account'
import { catalogOptions } from '../utils/catalog-options'
import { updateAccount } from '../utils/masters-api'
import { CatalogLoadAlert } from './catalog-load-alert'

/**
 * Edición de una cuenta del PUC. El código no se edita. Si la cuenta ya tiene movimientos, el API solo
 * acepta cambiar el nombre y lo que exige por movimiento, y rechaza lo demás con el motivo.
 */
export const EditAccountDialog = ({ account, onClose, onSaved }: EditAccountDialogProps) => {
  const { activeCompany } = useAuth()
  const { terms } = useActiveCompany()
  const { submitting, error, fieldError, run } = useSubmit()
  const accounts = useApiCatalog<Account>('/accounts', { isActive: 'true' })
  const parentOptions = useMemo(
    () => catalogOptions(accounts.items.filter((a) => !a.allowsPosting && a.publicId !== account.publicId)),
    [accounts.items, account.publicId],
  )

  const [name, setName] = useState(account.name)
  const [type, setType] = useState<AccountType>(account.type)
  const [nature, setNature] = useState<AccountNature>(account.nature)
  const [parentPublicId, setParentPublicId] = useState(account.parentPublicId ?? '')
  const [allowsPosting, setAllowsPosting] = useState(account.allowsPosting)
  const [requiresCostCenter, setRequiresCostCenter] = useState(account.requiresCostCenter)
  const [requiresParty, setRequiresParty] = useState(account.requiresParty)
  const canSubmit = !submitting && Boolean(name.trim())

  const onSubmit = async (e: FormEvent) => {
    e.preventDefault()
    if (!canSubmit || !activeCompany) return
    const saved = await run(() =>
      updateAccount(activeCompany.companyPublicId, account.publicId, {
        name: name.trim(),
        nature,
        type,
        parentPublicId: parentPublicId || null,
        allowsPosting,
        requiresCostCenter: allowsPosting && requiresCostCenter,
        requiresParty: allowsPosting && requiresParty,
      }),
    )
    if (saved) onSaved()
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title={`Editar cuenta ${account.code}`}
      description="El código no se puede cambiar. Con movimientos registrados solo cambian el nombre y lo que la cuenta exige por movimiento."
      footer={
        <>
          <Button size="md" variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
          <Button size="md" variant="primary" type="submit" form="edit-account-form" loading={submitting} disabled={!canSubmit}>
            Guardar cambios
          </Button>
        </>
      }
    >
      <form id="edit-account-form" className="grid gap-3.5" onSubmit={onSubmit} noValidate>
        {error && <Alert tone="error">{error}</Alert>}
        <CatalogLoadAlert catalogs={[{ name: 'cuentas de agrupación', state: accounts }]} />
        <Field id="edit-account-name" label="Nombre" tone={fieldError('name') ? 'error' : 'default'} help={fieldError('name')}>
          <Input id="edit-account-name" maxLength={200} value={name} invalid={!!fieldError('name')} onChange={(e) => setName(e.target.value)} />
        </Field>
        <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
          <Field id="edit-account-type" label="Tipo">
            <Select id="edit-account-type" value={type} onChange={(e) => setType(e.target.value as AccountType)}>
              {Object.entries(accountTypeLabels(terms)).map(([value, label]) => (
                <option key={value} value={value}>
                  {label}
                </option>
              ))}
            </Select>
          </Field>
          <Field id="edit-account-nature" label="Naturaleza">
            <Select id="edit-account-nature" value={nature} onChange={(e) => setNature(e.target.value as AccountNature)}>
              {Object.entries(accountNatureLabels(terms)).map(([value, label]) => (
                <option key={value} value={value}>
                  {label}
                </option>
              ))}
            </Select>
          </Field>
        </div>
        <Field id="edit-account-parent" label="Cuenta de agrupación" optional help="Solo se listan cuentas activas que no admiten movimientos.">
          <Combobox
            id="edit-account-parent"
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
