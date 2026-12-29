/** Qué revisa cada precondición del checklist de cierre, en lenguaje de la pantalla. */
export const PERIOD_CLOSE_CHECKLIST_LABELS: Record<string, string> = {
  periodOpen: 'El período está abierto',
  earlierPeriodsClosed: 'Los períodos anteriores están cerrados',
  noDraftEntries: 'Sin comprobantes en borrador',
  draftsBalanced: 'Borradores cuadrados',
  postedBalanced: 'Contabilizados cuadrados',
  noDraftInvoices: 'Sin facturas en borrador del período',
  noRejectedInvoices: 'Sin facturas rechazadas del período',
  noPendingReopenRequests: 'Sin reaperturas pendientes',
}
