import { useState } from 'react'
import type { FormEvent } from 'react'
import { useSubmit } from '../../lib/hooks/use-submit'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Dialog } from '../../ui/components/dialog'
import type { DisableMfaDialogProps } from '../props/disable-mfa-dialog-props'
import { disableMfa } from '../utils/auth-api'
import { MfaCodeField } from './mfa-code-field'

export const DisableMfaDialog = ({ onClose, onDisabled }: DisableMfaDialogProps) => {
  const { submitting, error, run } = useSubmit()
  const [code, setCode] = useState('')

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!code.trim() || submitting) return
    const disabled = await run(async () => {
      await disableMfa(code.trim())
      return true
    })
    if (disabled) onDisabled()
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title="Desactivar la verificación en dos pasos"
      description="Tu cuenta quedará protegida solo por la contraseña."
      footer={
        <>
          <Button onClick={onClose}>Conservarla</Button>
          <Button variant="danger" type="submit" form="disable-mfa-form" loading={submitting} disabled={!code.trim()}>
            Desactivar
          </Button>
        </>
      }
    >
      <form id="disable-mfa-form" className="grid gap-3.5" onSubmit={submit} noValidate>
        {error && <Alert tone="error">{error}</Alert>}
        <MfaCodeField id="disable-mfa-code" value={code} onChange={setCode} allowRecovery />
      </form>
    </Dialog>
  )
}
