import { useAuth } from '../../auth/hooks/use-auth'
import { useSubmit } from '../../lib/hooks/use-submit'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Dialog } from '../../ui/components/dialog'
import type { EditMemberDialogProps } from '../props/member-dialog-props'
import { revokeMember } from '../utils/companies-api'

export const RevokeMemberDialog = ({ member, onClose, onSaved }: EditMemberDialogProps) => {
  const { activeCompany } = useAuth()
  const { submitting, error, run } = useSubmit()

  const revoke = async () => {
    if (!activeCompany) return
    const revoked = await run(async () => {
      await revokeMember(activeCompany.companyPublicId, member.membershipPublicId)
      return true
    })
    if (revoked) onSaved(`${member.email} ya no tiene acceso.`)
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title="Quitar acceso"
      footer={
        <>
          <Button onClick={onClose}>Cancelar</Button>
          <Button variant="danger" loading={submitting} onClick={revoke}>
            Quitar acceso
          </Button>
        </>
      }
    >
      {error && <Alert tone="error">{error}</Alert>}
      <p className="text-sm">
        <b>{member.email}</b> dejará de ver {activeCompany?.companyName} y se cerrarán sus sesiones. Lo que registró se conserva. Puedes volver a agregarlo cuando
        quieras.
      </p>
    </Dialog>
  )
}
