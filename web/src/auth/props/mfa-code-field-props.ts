export type MfaCodeFieldProps = {
  id: string
  value: string
  onChange: (value: string) => void
  /** También se acepta un código de recuperación. */
  allowRecovery?: boolean
}
