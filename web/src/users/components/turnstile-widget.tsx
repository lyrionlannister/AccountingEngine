import { useEffect, useRef, useState } from 'react'
import { Alert } from '../../ui/components/alert'
import type { TurnstileWidgetProps } from '../props/turnstile-widget-props'
import { loadTurnstile } from '../utils/turnstile'

/** Verificación anti-abuso de Cloudflare. Para reiniciarla se monta de nuevo con otra `key`. */
export const TurnstileWidget = ({ siteKey, onToken }: TurnstileWidgetProps) => {
  const containerRef = useRef<HTMLDivElement>(null)
  const [failed, setFailed] = useState(false)

  useEffect(() => {
    let removed = false
    let cleanup = () => {}
    loadTurnstile()
      .then((turnstile) => {
        if (removed || !containerRef.current) return
        const widgetId = turnstile.render(containerRef.current, {
          sitekey: siteKey,
          language: 'es',
          callback: (token) => {
            setFailed(false)
            onToken(token)
          },
          'expired-callback': () => onToken(null),
          'error-callback': () => {
            setFailed(true)
            onToken(null)
          },
        })
        cleanup = () => turnstile.remove(widgetId)
      })
      .catch(() => {
        if (!removed) setFailed(true)
      })
    return () => {
      removed = true
      cleanup()
    }
  }, [siteKey, onToken])

  return (
    <div className="grid gap-2">
      <div ref={containerRef} />
      {failed && (
        <Alert tone="error">
          No se pudo completar la verificación de seguridad. Revisa tu conexión o desactiva el bloqueador de anuncios y recarga la página.
        </Alert>
      )}
    </div>
  )
}
