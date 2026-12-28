import { useEffect, useRef } from 'react'
import type { ThreeDsFrameProps } from '../props/three-ds-frame-props'

/**
 * Autenticación del banco. El contenido es de terceros: se carga en una página aparte, sin acceso a la sesión ni al
 * resto de la web (sandbox sin `allow-same-origin`), y con su propia política de contenido.
 */
export const ThreeDsFrame = ({ html }: ThreeDsFrameProps) => {
  const frameRef = useRef<HTMLIFrameElement>(null)

  useEffect(() => {
    const onMessage = (event: MessageEvent) => {
      const frame = frameRef.current?.contentWindow
      // Aislado, el iframe no tiene un origen que se pueda nombrar: se le reconoce por su ventana.
      if (frame && event.source === frame && event.data === '3ds-ready') frame.postMessage(html, '*')
    }
    window.addEventListener('message', onMessage)
    return () => window.removeEventListener('message', onMessage)
  }, [html])

  return (
    <iframe
      ref={frameRef}
      title="Autenticación 3D Secure del banco"
      src="/3ds.html"
      sandbox="allow-forms allow-scripts"
      className="min-h-96 w-full rounded-md border border-line bg-surface"
    />
  )
}
