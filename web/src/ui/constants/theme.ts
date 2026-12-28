import type { Theme } from '../types/theme'

/** `public/theme.js` lee esta misma clave antes de que cargue la aplicación. */
export const THEME_STORAGE_KEY = 'theme'

export const THEME_LABELS: Record<Theme, string> = {
  light: 'Tema claro',
  dark: 'Tema oscuro',
  system: 'Tema del sistema',
}
