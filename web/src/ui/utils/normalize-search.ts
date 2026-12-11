/** Texto para comparar en una búsqueda: sin mayúsculas ni acentos ("Depósitos" y "depositos" coinciden). */
export const normalizeSearch = (text: string): string =>
  text
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .toLowerCase()
