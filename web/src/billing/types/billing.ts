export type BillingPlan = {
  key: string
  name: string
  countryCode: string
  currencyCode: string
  price: number
  periodMonths: number
  trialDays: number
  maxCompanies: number
  maxUsers: number
}

export type Subscription = {
  publicId: string
  planKey: string
  planName: string
  price: number
  currencyCode: string
  periodMonths: number
  status: 'Trial' | 'Active' | 'Grace' | 'Expired' | 'Cancelled'
  providerKey: string
  providerEnvironment: string
  cardBrand: string | null
  cardLastFour: string | null
  cardExpMonth: string | null
  cardExpYear: string | null
  paymentSourceStatus: string | null
  trialEndsAt: string | null
  currentPeriodEnd: string | null
  nextChargeAt: string | null
  cancelAtPeriodEnd: boolean
  /** Hay un período por pagar: solo entonces se puede cobrar. */
  chargeDue: boolean
}

export type BillingOverview = {
  countryCode: string
  gatewayAvailable: boolean
  providerKey: string | null
  providerEnvironment: string | null
  plans: BillingPlan[]
  subscription: Subscription | null
}

export type CheckoutConfig = {
  providerKey: string
  environment: string
  publicKey: string
  acceptanceToken: string
  acceptancePermalink: string
  personalAuthToken: string
  personalAuthPermalink: string
}

export type CheckoutResult = {
  subscription: Subscription
  paymentSourceStatus: string
  threeDsStep: string | null
  threeDsHtml: string | null
  chargeAttempted: boolean
  chargeStatus: string | null
  message: string | null
}
