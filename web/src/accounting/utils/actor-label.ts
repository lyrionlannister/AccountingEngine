/** Cómo se muestra quién hizo algo: el API solo entrega el id del usuario (no su nombre). */
export const actorLabel = (actor: string, currentUser: string | null): string => (actor === currentUser ? 'Tú' : `Usuario ${actor}`)
