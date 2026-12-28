// Aplica el tema elegido antes de pintar, para que la página no parpadee en el otro. Va en un archivo porque la
// política de contenido no permite scripts en línea. La clave es la misma de src/ui/constants/theme.ts.
try {
  const theme = localStorage.getItem('theme')
  if (theme === 'light' || theme === 'dark') document.documentElement.dataset.theme = theme
} catch {
  // Almacenamiento bloqueado: se sigue el tema del sistema.
}
