import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import type { MfaCodeFieldProps } from '../props/mfa-code-field-props'

export const MfaCodeField = ({ id, value, onChange, allowRecovery = false }: MfaCodeFieldProps) => (
  <Field
    id={id}
    label="Código de verificación"
    help={allowRecovery ? 'Los 6 dígitos de tu aplicación, o uno de tus códigos de recuperación.' : 'Los 6 dígitos que muestra tu aplicación.'}
  >
    <Input
      id={id}
      autoComplete="one-time-code"
      inputMode={allowRecovery ? 'text' : 'numeric'}
      maxLength={32}
      mono
      value={value}
      onChange={(e) => onChange(e.target.value)}
    />
  </Field>
)
