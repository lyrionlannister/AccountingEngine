import { useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { useSubmit } from '../../lib/hooks/use-submit'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import type { MfaStepProps } from '../props/mfa-step-props'
import type { LoginResponse } from '../types/auth'
import { confirmRequiredEnrollment, startRequiredEnrollment, verifyMfa } from '../utils/auth-api'
import { MfaCodeField } from './mfa-code-field'
import { MfaEnrollment } from './mfa-enrollment'

/** Segundo paso del ingreso: pide el código o, si la cuenta está obligada y no la tiene, activa la verificación. */
export const MfaStep = ({ pending, onVerified, onBack }: MfaStepProps) => {
  const { submitting, error, run } = useSubmit()
  const [code, setCode] = useState('')
  // La sesión ya está abierta al confirmar, pero antes de entrar se muestran los códigos de recuperación.
  const confirmed = useRef<LoginResponse | null>(null)

  const back = (
    <Button variant="ghost" onClick={onBack}>
      Volver a la contraseña
    </Button>
  )

  if (pending.enrollmentRequired) {
    return (
      <div className="grid gap-4">
        <Alert tone="info">Tu rol exige verificación en dos pasos. Actívala para entrar.</Alert>
        <MfaEnrollment
          onStart={() => startRequiredEnrollment(pending.challenge)}
          onConfirm={async (enrollCode) => {
            confirmed.current = await confirmRequiredEnrollment(pending.challenge, enrollCode)
            return confirmed.current.recoveryCodes ?? []
          }}
          onDone={() => {
            if (confirmed.current) onVerified(confirmed.current)
          }}
        />
        {back}
      </div>
    )
  }

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!code.trim() || submitting) return
    const response = await run(() => verifyMfa(pending.challenge, code.trim()))
    if (response) onVerified(response)
  }

  return (
    <form className="grid gap-4" onSubmit={submit} noValidate>
      {error && <Alert tone="error">{error}</Alert>}
      <MfaCodeField id="mfa-code" value={code} onChange={setCode} allowRecovery />
      <Button type="submit" variant="primary" loading={submitting} disabled={!code.trim()}>
        Verificar
      </Button>
      {back}
    </form>
  )
}
