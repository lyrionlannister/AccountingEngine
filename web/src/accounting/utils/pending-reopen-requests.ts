import type { AuditTrailEntry, PendingReopenRequest } from '../types/audit-trail'

/**
 * Solicitudes de reapertura sin resolver: las que tienen evento "solicitada" y ningún "resuelta". El API no tiene un
 * listado de solicitudes, así que se reconstruyen desde la auditoría (que sí guarda el id de cada solicitud).
 */
export const pendingReopenRequests = (events: AuditTrailEntry[]): PendingReopenRequest[] => {
  const resolved = new Set(
    events.filter((e) => e.operation === 'PeriodReopenResolved' && e.periodReopenRequestPublicId).map((e) => e.periodReopenRequestPublicId),
  )
  return events
    .filter((e) => e.operation === 'PeriodReopenRequested' && e.periodReopenRequestPublicId && !resolved.has(e.periodReopenRequestPublicId))
    .map((e) => ({ publicId: e.periodReopenRequestPublicId!, requestedBy: e.actor, requestedAt: e.occurredAt, accountingPeriodPublicId: e.accountingPeriodPublicId, reason: e.notes }))
    .sort((a, b) => a.requestedAt.localeCompare(b.requestedAt))
}
