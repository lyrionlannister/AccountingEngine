import { useState } from 'react'
import type { FormEvent } from 'react'
import { useAuth } from '../../auth/hooks/use-auth'
import { useSubmit } from '../../lib/hooks/use-submit'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Dialog } from '../../ui/components/dialog'
import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import type { AddMemberDialogProps } from '../props/member-dialog-props'
import type { CompanyRoleName } from '../types/company-member'
import { addMember } from '../utils/companies-api'
import { RoleField } from './role-field'

export const AddMemberDialog = ({ onClose, onAdded }: AddMemberDialogProps) => {
  const { activeCompany } = useAuth()
  const { submitting, error, fieldError, run } = useSubmit()
  const [email, setEmail] = useState('')
  const [role, setRole] = useState<CompanyRoleName>('Accountant')

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!activeCompany || !email.trim() || submitting) return
    const added = await run(() => addMember(activeCompany.companyPublicId, { email: email.trim(), role }))
    if (added) onAdded(added)
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title="Agregar miembro"
      description="La persona ya debe tener una cuenta en EsQuadra."
      footer={
        <>
          <Button onClick={onClose}>Cancelar</Button>
          <Button variant="primary" type="submit" form="member-form" loading={submitting} disabled={!email.trim()}>
            Agregar
          </Button>
        </>
      }
    >
      <form id="member-form" className="grid gap-3.5" onSubmit={submit} noValidate>
        {error && <Alert tone="error">{error}</Alert>}
        <Field id="member-email" label="Correo" tone={fieldError('email') ? 'error' : 'default'} help={fieldError('email')}>
          <Input
            id="member-email"
            type="email"
            autoComplete="off"
            maxLength={320}
            invalid={Boolean(fieldError('email'))}
            value={email}
            onChange={(e) => setEmail(e.target.value)}
          />
        </Field>
        <RoleField id="member-role" value={role} onChange={setRole} />
      </form>
    </Dialog>
  )
}
