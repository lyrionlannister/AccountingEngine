/**
 * Aviso interno de que el hub empujó una notificación nueva para este usuario. La campana lo escucha y
 * vuelve a leer su lista por el API; el sondeo periódico queda como respaldo si el hub no está.
 */
export const NOTIFICATION_CREATED_EVENT = 'esquadra:notification-created'
