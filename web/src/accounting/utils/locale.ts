/** Locale y moneda base según el país de la empresa activa (MX/CO). */
export const localeForCountry = (countryCode?: string | null): string =>
  countryCode === 'CO' ? 'es-CO' : 'es-MX'

export const baseCurrencyForCountry = (countryCode?: string | null): string =>
  countryCode === 'CO' ? 'COP' : 'MXN'
