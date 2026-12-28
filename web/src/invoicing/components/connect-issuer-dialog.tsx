import { useState } from 'react'
import type { FormEvent } from 'react'
import { useAuth } from '../../auth/hooks/use-auth'
import { useSubmit } from '../../lib/hooks/use-submit'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Dialog } from '../../ui/components/dialog'
import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import { Select } from '../../ui/components/select'
import type { ConnectIssuerDialogProps } from '../props/invoicing-props'
import { taxLabel, taxOptions, toBasisPoints } from '../utils/invoice-draft'
import { connectIssuer } from '../utils/invoicing-api'

const toRangeId = (text: string): number | null => (/^\d+$/.test(text.trim()) ? Number(text.trim()) : null)

/** Conecta la empresa con su cuenta de facturación electrónica. Las credenciales no se guardan ni se vuelven a mostrar. */
export const ConnectIssuerDialog = ({ current, onClose, onConnected }: ConnectIssuerDialogProps) => {
  const { activeCompany } = useAuth()
  const { submitting, error, fieldError, run } = useSubmit()
  const initialTax = current ? toBasisPoints(current.defaultTaxRate) : 1900
  const [form, setForm] = useState({
    taxId: current?.taxId ?? '',
    legalName: current?.legalName ?? '',
    numberingRangeId: current?.numberingRangeId?.toString() ?? '',
    creditNoteRangeId: current?.creditNoteRangeId?.toString() ?? '',
    clientId: '',
    clientSecret: '',
    username: '',
    password: '',
  })
  const [tax, setTax] = useState(initialTax)

  const rangeInvalid = (text: string) => text.trim() !== '' && toRangeId(text) === null
  const canSubmit =
    !submitting &&
    [form.taxId, form.legalName, form.clientId, form.clientSecret, form.username, form.password].every((v) => v.trim()) &&
    !rangeInvalid(form.numberingRangeId) &&
    !rangeInvalid(form.creditNoteRangeId)

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!activeCompany || !canSubmit) return
    const connected = await run(() =>
      connectIssuer(activeCompany.companyPublicId, {
        taxId: form.taxId.trim(),
        legalName: form.legalName.trim(),
        numberingRangeId: toRangeId(form.numberingRangeId),
        creditNoteRangeId: toRangeId(form.creditNoteRangeId),
        clientId: form.clientId.trim(),
        clientSecret: form.clientSecret,
        username: form.username.trim(),
        password: form.password,
        defaultTaxRate: tax / 10_000,
      }),
    )
    if (connected) onConnected()
  }

  const input = (name: keyof typeof form, label: string, options: { type?: string; help?: string; optional?: boolean; numeric?: boolean } = {}) => {
    const invalid = Boolean(fieldError(name)) || (options.numeric === true && rangeInvalid(form[name]))
    return (
      <Field
        id={`issuer-${name}`}
        label={label}
        optional={options.optional}
        tone={invalid ? 'error' : 'default'}
        help={fieldError(name) ?? (invalid ? 'Escribe solo números.' : options.help)}
      >
        <Input
          id={`issuer-${name}`}
          type={options.type ?? 'text'}
          inputMode={options.numeric ? 'numeric' : undefined}
          autoComplete={options.type === 'password' ? 'new-password' : 'off'}
          invalid={invalid}
          value={form[name]}
          onChange={(e) => setForm((f) => ({ ...f, [name]: e.target.value }))}
        />
      </Field>
    )
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title={current ? 'Cambiar emisor' : 'Conectar emisor'}
      description="Los datos de la empresa ante la DIAN y las credenciales de su cuenta de Factus."
      footer={
        <>
          <Button onClick={onClose}>Cancelar</Button>
          <Button variant="primary" type="submit" form="issuer-form" loading={submitting} disabled={!canSubmit}>
            Conectar
          </Button>
        </>
      }
    >
      <form id="issuer-form" className="grid gap-3.5" onSubmit={submit} noValidate>
        {error && <Alert tone="error">{error}</Alert>}
        <div className="grid gap-3.5 md:grid-cols-2">
          {input('taxId', 'NIT')}
          {input('legalName', 'Razón social')}
          {input('clientId', 'Client ID')}
          {input('clientSecret', 'Client secret', { type: 'password' })}
          {input('username', 'Usuario de Factus')}
          {input('password', 'Contraseña de Factus', { type: 'password' })}
          {input('numberingRangeId', 'Rango para facturas', { optional: true, numeric: true, help: 'Identificador del rango. Vacío usa el de la cuenta.' })}
          {input('creditNoteRangeId', 'Rango para notas crédito', { optional: true, numeric: true })}
          <Field id="issuer-tax" label="IVA por defecto">
            <Select id="issuer-tax" value={tax} onChange={(e) => setTax(Number(e.target.value))}>
              {taxOptions(initialTax).map((value) => (
                <option key={value} value={value}>
                  {taxLabel(value)}
                </option>
              ))}
            </Select>
          </Field>
        </div>
        <Alert tone="info">EsQuadra no guarda las credenciales: las entrega al servicio de facturación. Para cambiar algo tendrás que escribirlas de nuevo.</Alert>
      </form>
    </Dialog>
  )
}
