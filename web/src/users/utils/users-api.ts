import { postJson } from '../../lib/http'
import type { RegisterRequest, RegisterResponse } from '../types/register'

export const register = (request: RegisterRequest): Promise<RegisterResponse> =>
  postJson<RegisterResponse>('/users/register', request, { anonymous: true })

export const verifyEmail = (token: string): Promise<{ message: string }> =>
  postJson<{ message: string }>('/users/verify-email', { token }, { anonymous: true })

export const resendVerification = (email: string): Promise<{ message: string }> =>
  postJson<{ message: string }>('/users/resend-verification', { email }, { anonymous: true })

export const forgotPassword = (email: string): Promise<{ message: string }> =>
  postJson<{ message: string }>('/users/forgot-password', { email }, { anonymous: true })

export const resetPassword = (token: string, newPassword: string): Promise<{ message: string }> =>
  postJson<{ message: string }>('/users/reset-password', { token, newPassword }, { anonymous: true })
