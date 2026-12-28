import { getJson, postJson } from '../../lib/http'
import type { LoginRequest, LoginResponse, MeResponse, MfaEnrollmentData } from '../types/auth'

export const login = (request: LoginRequest): Promise<LoginResponse> =>
  postJson<LoginResponse>('/auth/login', request, { anonymous: true })

export const logout = (): Promise<void> => postJson<void>('/auth/logout')

/** Usuario de la cookie de sesión. `anonymous` para sondear al arrancar sin que un 401 abra "Tu sesión venció". */
export const fetchMe = (options: { anonymous?: boolean } = {}): Promise<MeResponse> =>
  getJson<MeResponse>('/auth/me', undefined, options)

// Con el reto del login (todavía sin sesión).
export const verifyMfa = (challenge: string, code: string): Promise<LoginResponse> =>
  postJson<LoginResponse>('/auth/mfa/verify', { challenge, code }, { anonymous: true })

export const startRequiredEnrollment = (challenge: string): Promise<MfaEnrollmentData> =>
  postJson<MfaEnrollmentData>('/auth/mfa/enroll/start', { challenge }, { anonymous: true })

export const confirmRequiredEnrollment = (challenge: string, code: string): Promise<LoginResponse> =>
  postJson<LoginResponse>('/auth/mfa/enroll/confirm', { challenge, code }, { anonymous: true })

// Con la sesión abierta, desde la cuenta.
export const startEnrollment = (): Promise<MfaEnrollmentData> =>
  postJson<MfaEnrollmentData>('/auth/mfa/enroll/start-authenticated')

export const confirmEnrollment = (code: string): Promise<string[]> =>
  postJson<string[]>('/auth/mfa/enroll/confirm-authenticated', { code })

export const disableMfa = (code: string): Promise<void> => postJson<void>('/auth/mfa/disable', { code })

/** Permiso de un minuto para abrir el canal en vivo. */
export const requestHubTicket = (): Promise<{ ticket: string }> => postJson<{ ticket: string }>('/auth/hub-ticket')
