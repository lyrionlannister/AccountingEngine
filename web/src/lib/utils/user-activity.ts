let lastInput = Date.now()

const onInput = () => {
  lastInput = Date.now()
}

for (const event of ['pointerdown', 'keydown', 'wheel', 'touchstart']) window.addEventListener(event, onInput, { passive: true })

/** Sin tocar nada durante este tiempo, las consultas automáticas se detienen. */
export const BACKGROUND_ACTIVITY_WINDOW_MS = 5 * 60_000

/**
 * Si hay alguien usando la pantalla. Toda petición alarga la sesión del servidor: una consulta periódica sin esta
 * condición impediría que la sesión se cerrara por inactividad.
 */
export const isUserActive = (): boolean =>
  document.visibilityState === 'visible' && Date.now() - lastInput < BACKGROUND_ACTIVITY_WINDOW_MS
