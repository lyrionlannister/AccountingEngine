/** Clave aleatoria. No usa `crypto.randomUUID`, que solo existe en páginas servidas por https o localhost. */
export const newSubmissionKey = (): string =>
  Array.from(crypto.getRandomValues(new Uint8Array(16)), (byte) => byte.toString(16).padStart(2, '0')).join('')
