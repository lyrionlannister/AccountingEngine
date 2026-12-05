/** Términos que cambian según el país de la empresa (P-W4). */
export type Terminology = {
  /** Plural del registro contable: "Pólizas", "Comprobantes", "Asientos". */
  entries: string
  /** Singular: "Póliza", "Comprobante", "Asiento". */
  entry: string
  /** Acción de alta, con el género correcto: "Nueva póliza", "Nuevo comprobante". */
  newEntry: string
  /** Mensaje de 404 con la concordancia correcta: "Póliza no encontrada", "Comprobante no encontrado". */
  entryNotFound: string
}
