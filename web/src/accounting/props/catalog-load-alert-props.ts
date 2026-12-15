import type { ApiCatalogState } from '../../lib/types/api-catalog-state'

export type CatalogLoadAlertProps = {
  /** Catálogos de la pantalla con el nombre que se le muestra al usuario ("cuentas", "terceros"). */
  catalogs: { name: string; state: ApiCatalogState<unknown> }[]
}
