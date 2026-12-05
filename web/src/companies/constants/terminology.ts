import type { Terminology } from '../types/terminology'

/**
 * Terminología habitual por país (código ISO 3166-1 alfa-2 de la empresa). Agregar o ajustar un país es editar
 * este mapa; un país sin entrada usa el término neutro.
 */
export const TERMINOLOGY_BY_COUNTRY: Record<string, Terminology> = {
  MX: { entries: 'Pólizas', entry: 'Póliza', newEntry: 'Nueva póliza' },
  CO: { entries: 'Comprobantes', entry: 'Comprobante', newEntry: 'Nuevo comprobante' },
}

export const DEFAULT_TERMINOLOGY: Terminology = { entries: 'Asientos', entry: 'Asiento', newEntry: 'Nuevo asiento' }
