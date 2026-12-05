import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import type { QueryBoundaryProps } from '../props/query-boundary-props'

/** Estados de una lectura: error con reintento, carga visible, o el contenido. Nunca una pantalla muda. */
export const QueryBoundary = ({ loading, error, onRetry, children }: QueryBoundaryProps) => {
  if (error) {
    return (
      <Alert
        tone="error"
        action={
          onRetry && (
            <Button size="sm" variant="secondary" onClick={onRetry}>
              Reintentar
            </Button>
          )
        }
      >
        {error.message}
      </Alert>
    )
  }

  if (loading) {
    return (
      <p role="status" className="px-4.5 py-8 text-center text-[12.5px] text-muted">
        Cargando…
      </p>
    )
  }

  return <>{children}</>
}
