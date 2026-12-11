import { getJson, postJson } from '../../lib/http'
import type { LoginRequest, LoginResponse, MeResponse } from '../types/auth'

export const login = (request: LoginRequest): Promise<LoginResponse> =>
  postJson<LoginResponse>('/auth/login', request, { anonymous: true })

export const logout = (): Promise<void> => postJson<void>('/auth/logout')

/** Usuario de la cookie de sesión. `anonymous` para sondear al arrancar sin que un 401 abra "Tu sesión venció". */
export const fetchMe = (options: { anonymous?: boolean } = {}): Promise<MeResponse> =>
  getJson<MeResponse>('/auth/me', undefined, options)
