import type { Company } from './company'
import type { Terminology } from './terminology'

export type ActiveCompanyContextValue = {
  /** Detalle de la empresa activa; null mientras carga o si no se pudo leer. */
  company: Company | null
  terms: Terminology
}
