export type TurnstileWidgetProps = {
  siteKey: string
  /** El token al completar la verificación; null si venció o falló. */
  onToken: (token: string | null) => void
}
