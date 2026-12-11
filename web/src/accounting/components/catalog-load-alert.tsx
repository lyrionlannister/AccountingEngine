import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import type { CatalogLoadAlertProps } from '../props/catalog-load-alert-props'

/** Avisa qué catálogo de la captura no cargó, por qué, y deja reintentar: nunca un selector vacío sin explicación. */
export const CatalogLoadAlert = ({ catalogs }: CatalogLoadAlertProps) => {
  const failed = catalogs.filter((c) => c.state.error)
  if (failed.length === 0) return null

  return (
    <Alert
      tone="error"
      title={`No se pudo cargar el catálogo de ${failed.map((c) => c.name).join(', ')}:`}
      action={
        <Button size="sm" variant="secondary" onClick={() => failed.forEach((c) => c.state.reload())}>
          Reintentar
        </Button>
      }
    >
      {failed[0].state.error?.message} Sin el catálogo completo no se puede capturar con seguridad.
    </Alert>
  )
}
