export type RegisterRequest = {
  email: string
  password: string
  tenantName: string
  companyName: string
  countryCode: string
  /** Resultado de la verificación anti-abuso, si está configurada. */
  captchaToken?: string
}

export type RegisterResponse = {
  /** Aviso neutro del API: no dice si el correo ya tenía cuenta. */
  message: string
  /** El API abrió la sesión y puso la cookie: se entra directo sin pasar por el login. */
  sessionStarted: boolean
}
