import { useNavigate, useSearchParams } from 'react-router'
import { AuthLayout } from '../../auth/components/auth-layout'
import { useSubmit } from '../../lib/hooks/use-submit'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { BackToLogin } from '../components/back-to-login'
import { EmailRequestForm } from '../components/email-request-form'
import { resendVerification, verifyEmail } from '../utils/users-api'

/**
 * Confirma el correo con el enlace recibido. Se pide un clic en vez de confirmar al abrir: el enlace sirve una sola
 * vez y los filtros de correo suelen abrirlo antes que la persona.
 */
export const VerifyEmailPage = () => {
  const [searchParams] = useSearchParams()
  const token = searchParams.get('token')
  const navigate = useNavigate()
  const { submitting, error, run } = useSubmit()

  const verify = async () => {
    if (!token) return
    const response = await run(() => verifyEmail(token))
    if (response) navigate('/login', { replace: true, state: { registeredMessage: response.message } })
  }

  const askForLink = !token || error !== null

  return (
    <AuthLayout
      title="Verifica tu correo"
      description={askForLink ? 'Escribe tu correo y te enviamos un enlace nuevo. Vence a las 24 horas.' : 'Confirma que este correo es tuyo para activar tu cuenta.'}
    >
      {error && <Alert tone="error">{error}</Alert>}
      {token && (
        <Button variant={error ? 'secondary' : 'primary'} loading={submitting} onClick={verify}>
          {error ? 'Intentar de nuevo' : 'Verificar mi correo'}
        </Button>
      )}
      {askForLink && <EmailRequestForm submitLabel="Enviar enlace" onRequest={resendVerification} />}
      <BackToLogin />
    </AuthLayout>
  )
}
