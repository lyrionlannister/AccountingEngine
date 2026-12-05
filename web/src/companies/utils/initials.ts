/** Hasta dos iniciales de un nombre ("Comercializadora Demo SA" → "CD") para el riel colapsado. */
export const initials = (name: string): string =>
  name
    .split(/\s+/)
    .filter((word) => /^[\p{L}\p{N}]/u.test(word))
    .slice(0, 2)
    .map((word) => word[0].toUpperCase())
    .join('')
