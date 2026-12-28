import { useMemo, useState } from 'react'
import type { FormEvent } from 'react'
import { useSubmit } from '../../lib/hooks/use-submit'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import type { MfaEnrollmentProps } from '../props/mfa-enrollment-props'
import type { MfaEnrollmentData } from '../types/auth'
import { qrPath } from '../utils/qr-path'
import { MfaCodeField } from './mfa-code-field'

/** Activación de la verificación en dos pasos: escanear, confirmar un código y guardar los de recuperación. */
export const MfaEnrollment = ({ onStart, onConfirm, onDone }: MfaEnrollmentProps) => {
  const { submitting, error, run } = useSubmit()
  const [enrollment, setEnrollment] = useState<MfaEnrollmentData | null>(null)
  const [code, setCode] = useState('')
  const [recoveryCodes, setRecoveryCodes] = useState<string[] | null>(null)
  const qr = useMemo(() => (enrollment ? qrPath(enrollment.otpAuthUri) : null), [enrollment])

  const start = async () => {
    const started = await run(onStart)
    if (started) setEnrollment(started)
  }

  const confirm = async (e: FormEvent) => {
    e.preventDefault()
    if (!code.trim() || submitting) return
    const codes = await run(() => onConfirm(code.trim()))
    if (codes) setRecoveryCodes(codes)
  }

  if (recoveryCodes) {
    return (
      <div className="grid gap-4">
        <Alert tone="warning" title="Guarda estos códigos de recuperación.">
          Se muestran una sola vez. Cada uno sirve una vez para entrar si pierdes tu teléfono.
        </Alert>
        <ul className="grid grid-cols-2 gap-2 rounded border border-line bg-bg p-3 font-mono text-[12.5px]" aria-label="Códigos de recuperación">
          {recoveryCodes.map((recoveryCode) => (
            <li key={recoveryCode}>{recoveryCode}</li>
          ))}
        </ul>
        <Button variant="primary" onClick={onDone}>
          Ya los guardé
        </Button>
      </div>
    )
  }

  if (!enrollment || !qr) {
    return (
      <div className="grid gap-4">
        {error && <Alert tone="error">{error}</Alert>}
        <p className="text-sm text-muted">
          Necesitas una aplicación de autenticación en tu teléfono, como Google Authenticator, Microsoft Authenticator o 1Password.
        </p>
        <Button variant="primary" loading={submitting} onClick={start}>
          Configurar verificación
        </Button>
      </div>
    )
  }

  return (
    <form className="grid gap-4" onSubmit={confirm} noValidate>
      {error && <Alert tone="error">{error}</Alert>}
      <p className="text-sm text-muted">Escanea el código con tu aplicación y escribe los 6 dígitos que muestre.</p>
      {/* Negro sobre blanco también en tema oscuro: invertido, muchos lectores no lo reconocen. */}
      <svg
        role="img"
        aria-label="Código QR para tu aplicación de autenticación"
        viewBox={`0 0 ${qr.size} ${qr.size}`}
        shapeRendering="crispEdges"
        className="size-44 justify-self-center rounded"
      >
        <rect width={qr.size} height={qr.size} fill="#fff" />
        <path d={qr.path} fill="#000" />
      </svg>
      <div className="grid gap-1 text-[12.5px]">
        <span className="text-muted">¿No puedes escanearlo? Escribe esta clave en la aplicación:</span>
        <code className="font-mono break-all text-text select-all">{enrollment.secret}</code>
      </div>
      <MfaCodeField id="mfa-enroll-code" value={code} onChange={setCode} />
      <Button type="submit" variant="primary" loading={submitting} disabled={!code.trim()}>
        Activar
      </Button>
    </form>
  )
}
