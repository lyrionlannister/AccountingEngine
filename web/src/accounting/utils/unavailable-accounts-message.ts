/** Aviso para cuentas que dejaron de estar activas entre la captura y el envío; `remedy` dice qué hacer. */
export const unavailableAccountsMessage = (labels: string[], remedy: { one: string; many: string }): string =>
  labels.length === 1
    ? `La cuenta ${labels[0]} ya no está activa o no admite movimientos. ${remedy.one}`
    : `Las cuentas ${labels.join(', ')} ya no están activas o no admiten movimientos. ${remedy.many}`
