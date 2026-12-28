import { useState } from 'react'
import { Card } from '../../layout/components/card'
import { PageTitle } from '../../layout/components/page-title'
import { QueryBoundary } from '../../layout/components/query-boundary'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import { Alert } from '../../ui/components/alert'
import { Badge } from '../../ui/components/badge'
import { Button } from '../../ui/components/button'
import { DisableMfaDialog } from '../components/disable-mfa-dialog'
import { MfaEnrollment } from '../components/mfa-enrollment'
import type { MeResponse } from '../types/auth'
import { confirmEnrollment, startEnrollment } from '../utils/auth-api'

/** Datos y seguridad de la cuenta del usuario, comunes a todas sus empresas. */
export const AccountPage = () => {
  const { data, error, loading, reload } = useApiQuery<MeResponse>('/auth/me', { global: true })
  const [disabling, setDisabling] = useState(false)
  const [enrolling, setEnrolling] = useState(false)
  const [message, setMessage] = useState<string | null>(null)

  const finish = (text: string) => {
    setEnrolling(false)
    setDisabling(false)
    setMessage(text)
    reload()
  }

  return (
    <div className="grid content-start gap-5">
      <PageTitle section="Cuenta" title="Mi cuenta" description="Vale para todas tus empresas." />
      <div role="status" className="empty:-mb-5">{message && <Alert tone="success">{message}</Alert>}</div>
      <QueryBoundary loading={loading && !data} error={error} onRetry={reload}>
        {data && (
          <div className="grid max-w-150 gap-5">
            <Card title="Correo">
              <p className="text-sm break-all">{data.email}</p>
            </Card>
            <Card title="Verificación en dos pasos" description="Además de la contraseña, pide un código de tu teléfono al entrar.">
              {/* Mientras se activa no se cambia de vista: faltaría mostrar los códigos de recuperación. */}
              {enrolling ? (
                <MfaEnrollment onStart={startEnrollment} onConfirm={confirmEnrollment} onDone={() => finish('Verificación en dos pasos activada.')} />
              ) : (
                <div className="flex flex-wrap items-center justify-between gap-3">
                  <Badge tone={data.mfaEnabled ? 'success' : 'neutral'}>{data.mfaEnabled ? 'Activada' : 'Desactivada'}</Badge>
                  {data.mfaEnabled ? (
                    <Button variant="danger-secondary" onClick={() => setDisabling(true)}>
                      Desactivar
                    </Button>
                  ) : (
                    <Button
                      variant="primary"
                      onClick={() => {
                        setMessage(null)
                        setEnrolling(true)
                      }}
                    >
                      Activar
                    </Button>
                  )}
                </div>
              )}
            </Card>
          </div>
        )}
      </QueryBoundary>
      {disabling && <DisableMfaDialog onClose={() => setDisabling(false)} onDisabled={() => finish('Verificación en dos pasos desactivada.')} />}
    </div>
  )
}
