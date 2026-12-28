import { useState } from 'react'
import { THEME_STORAGE_KEY } from '../constants/theme'
import type { Theme } from '../types/theme'

const appliedTheme = (): Theme => {
  const theme = document.documentElement.dataset.theme
  return theme === 'light' || theme === 'dark' ? theme : 'system'
}

export const useTheme = () => {
  const [theme, setTheme] = useState(appliedTheme)

  const changeTheme = (next: Theme) => {
    if (next === 'system') delete document.documentElement.dataset.theme
    else document.documentElement.dataset.theme = next
    setTheme(next)
    try {
      if (next === 'system') localStorage.removeItem(THEME_STORAGE_KEY)
      else localStorage.setItem(THEME_STORAGE_KEY, next)
    } catch {
      // Almacenamiento bloqueado: el tema vale hasta recargar.
    }
  }

  return { theme, changeTheme }
}
