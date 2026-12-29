/** Caracteres mínimos para buscar; el API devuelve grupos vacíos por debajo de esto. */
export const GLOBAL_SEARCH_MIN_LENGTH = 2

/** Espera tras la última tecla antes de pedir al API, en milisegundos. */
export const GLOBAL_SEARCH_DEBOUNCE_MS = 250

/** Filas por grupo que pide el modal; el API acota igual aunque se pida más. */
export const GLOBAL_SEARCH_LIMIT = 5
