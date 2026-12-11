import { normalizeSearch } from './normalize-search'

/** true si cada palabra de `query` aparece en alguno de los textos, sin importar mayúsculas ni acentos. */
export const matchesSearch = (query: string, ...texts: string[]): boolean => {
  const words = normalizeSearch(query).split(/\s+/).filter(Boolean)
  if (words.length === 0) return true
  const haystack = normalizeSearch(texts.join(' '))
  return words.every((w) => haystack.includes(w))
}
