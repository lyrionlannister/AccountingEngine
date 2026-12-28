import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { useSessionChannel } from '../hooks/use-session-channel'
import type { ReauthenticateDialogProps } from '../props/reauthenticate-dialog-props'
import type { PendingMfa } from '../types/auth'
import { ApiError, NETWORK_ERROR_MESSAGE, getJson, getLastAuthenticatedActivity } from '../../lib/http'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Dialog } from '../../ui/components/dialog'
import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import { SESSION_CHECK_INTERVAL_MS } from '../constants/session-timing'
import { useAuth } from '../hooks/use-auth'
import { sessionWarning } from '../utils/session-warning'
import { MfaStep } from './mfa-step'

const TIME = new Intl.DateTimeFormat('es-MX', { hour: '2-digit', minute: '2-digit' })

/** La hora en es-MX puede terminar en "a.m.": no se le agrega otro punto. */
const timeSentence = (at: number) => {
  const time = TIME.format(at)
  return time.endsWith('.') ? time : `${time}.`
}

/**
 * Vigila la sesión sin desmontar la pantalla: avisa antes de que venza (por la hora del token o por inactividad) y,
 * si vence, pide volver a entrar en un diálogo encima de lo que se estaba capturando. Tras volver a entrar, lo
 * capturado sigue ahí y basta con repetir la acción.
 */
export const SessionMonitor = () => {
  const { expiresAt, email, sessionExpired, expireSession, logout } = useAuth()
  const [now, setNow] = useState(() => Date.now())
  const [keepingAlive, setKeepingAlive] = useState(false)
  useSessionChannel(!sessionExpired)

  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), SESSION_CHECK_INTERVAL_MS)
    return () => clearInterval(timer)
  }, [])

  const warning = sessionWarning(now, expiresAt === null ? null : Math.floor(expiresAt / 1000), getLastAuthenticatedActivity())

  useEffect(() => {
    if (warning.kind === 'expired' && !sessionExpired) expireSession()
  }, [warning.kind, sessionExpired, expireSession])

  const keepAlive = async () => {
    setKeepingAlive(true)
    try {
      await getJson('/companies?pageSize=1')
    } catch {
      // un 401 ya marca la sesión como vencida; cualquier otro error se verá al seguir trabajando
    } finally {
      setKeepingAlive(false)
      setNow(Date.now())
    }
  }

  if (sessionExpired) return <ReauthenticateDialog email={email} onLogout={logout} />

  if (warning.kind === 'token' || warning.kind === 'idle') {
    return (
      <div className="pointer-events-none fixed inset-x-0 bottom-4 z-40 flex justify-center px-4 md:bottom-6">
        <div role="status" className="pointer-events-auto w-full max-w-2xl shadow-float">
          <Alert
            tone="warning"
            title={warning.kind === 'token' ? `Tu sesión vence a las ${timeSentence(warning.at)}` : `Por inactividad, tu sesión se cerrará a las ${timeSentence(warning.at)}`}
            action={
              warning.kind === 'idle' ? (
                <Button size="sm" variant="secondary" loading={keepingAlive} onClick={keepAlive}>
                  Seguir conectado
                </Button>
              ) : undefined
            }
          >
            {warning.kind === 'token'
              ? 'Guarda lo que estés capturando. Después tendrás que volver a escribir tu contraseña; lo que tengas en pantalla no se pierde.'
              : 'Si sigues trabajando, la sesión continúa.'}
          </Alert>
        </div>
      </div>
    )
  }

  return null
}

const ReauthenticateDialog = ({ email: knownEmail, onLogout }: ReauthenticateDialogProps) => {
  const { login, completeLogin } = useAuth()
  const [pending, setPending] = useState<PendingMfa | null>(null)
  const [email, setEmail] = useState(knownEmail ?? '')
  const [password, setPassword] = useState('')
  const [submitting, setSubmitting] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!email || !password || submitting) return
    setSubmitting(true)
    setError(null)
    try {
      const pendingMfa = await login({ email, password })
      if (pendingMfa) {
        setPending(pendingMfa)
        setPassword('')
        setSubmitting(false)
      }
    } catch (err) {
      setError(err instanceof ApiError ? err.message : NETWORK_ERROR_MESSAGE)
      setSubmitting(false)
    }
  }

  if (pending) {
    return (
      <Dialog
        open
        dismissible={false}
        onClose={() => {}}
        title="Verificación en dos pasos"
        description="Tu contraseña es correcta. Lo que tienes en pantalla no se pierde."
      >
        <MfaStep pending={pending} onVerified={(response) => completeLogin(pending.email, response)} onBack={() => setPending(null)} />
      </Dialog>
    )
  }

  return (
    <Dialog
      open
      dismissible={false}
      onClose={() => {}}
      title="Tu sesión venció"
      description="Vuelve a escribir tu contraseña para seguir donde estabas. Lo que tienes en pantalla no se pierde."
      footer={
        <>
          <Button size="md" variant="secondary" onClick={() => void onLogout()}>
            Salir
          </Button>
          <Button size="md" variant="primary" type="submit" form="reauth-form" loading={submitting} disabled={!email || !password}>
            Volver a entrar
          </Button>
        </>
      }
    >
      <form id="reauth-form" className="grid gap-3.5" onSubmit={submit} noValidate>
        {error && <Alert tone="error">{error}</Alert>}
        <Alert tone="info">
          Si una acción falló porque la sesión venció, repítela después de entrar: no se guardó nada.
        </Alert>
        <Field id="reauth-email" label="Correo">
          <Input id="reauth-email" type="email" autoComplete="username" value={email} onChange={(e) => setEmail(e.target.value)} />
        </Field>
        <Field id="reauth-password" label="Contraseña">
          <Input
            id="reauth-password"
            type="password"
            autoComplete="current-password"
            value={password}
            onChange={(e) => setPassword(e.target.value)}
          />
        </Field>
      </form>
    </Dialog>
  )
}
