import { useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { AuthLayout } from '../../auth/components/auth-layout'
import { useSubmit } from '../../lib/hooks/use-submit'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import { BackToLogin } from '../components/back-to-login'
import { PASSWORD_MIN_LENGTH } from '../constants/password-policy'
import { resetPassword } from '../utils/users-api'

export const ResetPasswordPage = () => {
  const [searchParams] = useSearchParams()
  const token = searchParams.get('token')
  const navigate = useNavigate()
  const { submitting, error, fieldError, run } = useSubmit()
  const [password, setPassword] = useState('')
  const [confirmation, setConfirmation] = useState('')

  const tooShort = password.length > 0 && password.length < PASSWORD_MIN_LENGTH
  const mismatch = confirmation.length > 0 && confirmation !== password
  const canSubmit = !submitting && password.length >= PASSWORD_MIN_LENGTH && confirmation === password

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!token || !canSubmit) return
    const response = await run(() => resetPassword(token, password))
    if (response) navigate('/login', { replace: true, state: { registeredMessage: response.message } })
  }

  const requestLink = (
    <Link to="/recuperar-contrasena" className="text-link underline">
      Pide un enlace nuevo
    </Link>
  )

  if (!token) {
    return (
      <AuthLayout title="Crea una contraseña nueva">
        <Alert tone="error">El enlace está incompleto. {requestLink}.</Alert>
        <BackToLogin />
      </AuthLayout>
    )
  }

  return (
    <AuthLayout title="Crea una contraseña nueva" description="Al guardarla se cierran todas tus sesiones abiertas.">
      {error && (
        <Alert tone="error">
          {error} {requestLink}.
        </Alert>
      )}
      <form className="grid gap-4" onSubmit={submit} noValidate>
        <Field
          id="new-password"
          label="Contraseña nueva"
          tone={tooShort || fieldError('newPassword') ? 'error' : 'default'}
          help={fieldError('newPassword') ?? `Al menos ${PASSWORD_MIN_LENGTH} caracteres.`}
        >
          <Input id="new-password" type="password" autoComplete="new-password" invalid={tooShort} value={password} onChange={(e) => setPassword(e.target.value)} />
        </Field>
        <Field id="confirm-password" label="Repite la contraseña" tone={mismatch ? 'error' : 'default'} help={mismatch ? 'Las contraseñas no coinciden.' : undefined}>
          <Input id="confirm-password" type="password" autoComplete="new-password" invalid={mismatch} value={confirmation} onChange={(e) => setConfirmation(e.target.value)} />
        </Field>
        <Button type="submit" variant="primary" loading={submitting} disabled={!canSubmit}>
          Guardar contraseña
        </Button>
      </form>
      <BackToLogin />
    </AuthLayout>
  )
}
