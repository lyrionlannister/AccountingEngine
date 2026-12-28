import { AuthLayout } from '../../auth/components/auth-layout'
import { BackToLogin } from '../components/back-to-login'
import { EmailRequestForm } from '../components/email-request-form'
import { forgotPassword } from '../utils/users-api'

export const ForgotPasswordPage = () => (
  <AuthLayout title="Recupera tu contraseña" description="Te enviamos un enlace para crear una nueva. Vence a los 30 minutos.">
    <EmailRequestForm submitLabel="Enviar enlace" onRequest={forgotPassword} />
    <BackToLogin />
  </AuthLayout>
)
