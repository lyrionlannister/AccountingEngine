/** Datos del JWT que la web necesita: quién es el usuario (sub) y cuándo vence el token (exp, en segundos). */
export type TokenClaims = { sub: string | null; exp: number | null }

/**
 * Lee el payload del JWT sin verificarlo: la firma la valida el API en cada petición. Solo sirve para mostrar
 * ("es tu solicitud", "tu sesión vence pronto"), nunca para decidir permisos.
 */
export const readTokenClaims = (token: string | null): TokenClaims => {
  if (!token) return { sub: null, exp: null }
  try {
    const payload = token.split('.')[1]
    const json = atob(payload.replace(/-/g, '+').replace(/_/g, '/').padEnd(Math.ceil(payload.length / 4) * 4, '='))
    const data = JSON.parse(json) as { sub?: unknown; exp?: unknown }
    return {
      sub: typeof data.sub === 'string' ? data.sub : typeof data.sub === 'number' ? String(data.sub) : null,
      exp: typeof data.exp === 'number' ? data.exp : null,
    }
  } catch {
    return { sub: null, exp: null }
  }
}
