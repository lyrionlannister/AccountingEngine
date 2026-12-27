import { ApiError, getJson, postJson } from '../../lib/http'
import type { LoginRequest, LoginResponse, MeResponse } from '../types/auth'

export const MFA_UNSUPPORTED_MESSAGE =
  'Tu cuenta pide verificación en dos pasos y la versión web todavía no la admite. Avisa a soporte para poder entrar.'

export const login = async (request: LoginRequest): Promise<LoginResponse> => {
  const response = await postJson<LoginResponse>('/auth/login', request, { anonymous: true })
  // Con reto pendiente el API no abrió sesión: entrar aquí mostraría "Tu sesión venció" en la primera petición.
  if (response.mfaChallenge) throw new ApiError(403, MFA_UNSUPPORTED_MESSAGE)
  return response
}

export const logout = (): Promise<void> => postJson<void>('/auth/logout')

/** Usuario de la cookie de sesión. `anonymous` para sondear al arrancar sin que un 401 abra "Tu sesión venció". */
export const fetchMe = (options: { anonymous?: boolean } = {}): Promise<MeResponse> =>
  getJson<MeResponse>('/auth/me', undefined, options)
