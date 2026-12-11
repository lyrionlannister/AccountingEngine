export type RegisterRequest = {
  email: string
  password: string
  tenantName: string
  companyName: string
  countryCode: string
}

export type RegisterResponse = {
  ownerPublicId: string
  tenantPublicId: string
  companyPublicId: string
  membershipPublicId: string
  /** El API abrió la sesión y puso la cookie: se entra directo sin pasar por el login. */
  sessionStarted: boolean
}
