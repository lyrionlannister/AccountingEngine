import { useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useLocation, useNavigate } from 'react-router'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import { ApiError } from '../../lib/http'
import { AuthLayout } from '../components/auth-layout'
import { MfaStep } from '../components/mfa-step'
import { useAuth } from '../hooks/use-auth'
import type { PendingMfa } from '../types/auth'

export const LoginPage = () => {
  const { login, completeLogin } = useAuth()
  const navigate = useNavigate()
  const location = useLocation() as { state?: { registeredMessage?: string } }

  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [loading, setLoading] = useState(false)
  const [pending, setPending] = useState<PendingMfa | null>(null)

  const onSubmit = async (e: FormEvent) => {
    e.preventDefault()
    setError(null)
    setLoading(true)
    try {
      const pendingMfa = await login({ email, password })
      if (pendingMfa) {
        setPending(pendingMfa)
        setPassword('')
      } else navigate('/panel', { replace: true })
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo iniciar sesión. Intenta de nuevo.')
    } finally {
      setLoading(false)
    }
  }

  if (pending) {
    return (
      <AuthLayout title="Verificación en dos pasos">
        <MfaStep
          pending={pending}
          onVerified={(response) => {
            completeLogin(pending.email, response)
            navigate('/panel', { replace: true })
          }}
          onBack={() => setPending(null)}
        />
      </AuthLayout>
    )
  }

  return (
    <AuthLayout title="Iniciar sesión" description="Accede a tu empresa en EsQuadra.">
      {location.state?.registeredMessage && <Alert tone="success">{location.state.registeredMessage}</Alert>}
      {error && <Alert tone="error">{error}</Alert>}

      <form className="grid gap-4" onSubmit={onSubmit}>
        <Field id="email" label="Correo">
          <Input
            id="email"
            type="email"
            autoComplete="username"
            required
            value={email}
            onChange={(e) => setEmail(e.target.value)}
          />
        </Field>

        <Field id="password" label="Contraseña">
          <Input
            id="password"
            type="password"
            autoComplete="current-password"
            required
            value={password}
            onChange={(e) => setPassword(e.target.value)}
          />
        </Field>

        <Button type="submit" variant="primary" size="md" loading={loading}>
          Iniciar sesión
        </Button>
      </form>

      <p className="flex flex-wrap justify-center gap-x-4 text-[12.5px]">
        <Link to="/recuperar-contrasena" className="inline-flex min-h-11 items-center text-link hover:underline md:min-h-0">
          Olvidé mi contraseña
        </Link>
        <Link to="/verificar-correo" className="inline-flex min-h-11 items-center text-link hover:underline md:min-h-0">
          Verificar mi correo
        </Link>
      </p>

      <p className="text-center text-[12.5px] text-muted">
        ¿No tienes cuenta?{' '}
        <Link to="/registro" className="text-link hover:underline">
          Regístrate
        </Link>
      </p>
    </AuthLayout>
  )
}
