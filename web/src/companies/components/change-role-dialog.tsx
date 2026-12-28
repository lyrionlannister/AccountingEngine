import { useState } from 'react'
import type { FormEvent } from 'react'
import { useAuth } from '../../auth/hooks/use-auth'
import { useSubmit } from '../../lib/hooks/use-submit'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Dialog } from '../../ui/components/dialog'
import type { EditMemberDialogProps } from '../props/member-dialog-props'
import { changeMemberRole } from '../utils/companies-api'
import { RoleField } from './role-field'

export const ChangeRoleDialog = ({ member, onClose, onSaved }: EditMemberDialogProps) => {
  const { activeCompany } = useAuth()
  const { submitting, error, run } = useSubmit()
  const [role, setRole] = useState(member.role)

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!activeCompany || role === member.role || submitting) return
    const saved = await run(async () => {
      await changeMemberRole(activeCompany.companyPublicId, member.membershipPublicId, role)
      return true
    })
    if (saved) onSaved(`Se cambió el rol de ${member.email}.`)
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title="Cambiar rol"
      description={member.email}
      footer={
        <>
          <Button onClick={onClose}>Cancelar</Button>
          <Button variant="primary" type="submit" form="role-form" loading={submitting} disabled={role === member.role}>
            Guardar rol
          </Button>
        </>
      }
    >
      <form id="role-form" className="grid gap-3.5" onSubmit={submit} noValidate>
        {error && <Alert tone="error">{error}</Alert>}
        <RoleField id="change-role" value={role} onChange={setRole} />
        <Alert tone="info">Se cerrarán sus sesiones: tendrá que volver a entrar con su rol nuevo.</Alert>
      </form>
    </Dialog>
  )
}
