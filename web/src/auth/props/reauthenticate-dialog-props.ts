export type ReauthenticateDialogProps = {
  email: string | null
  onLogout: () => Promise<void>
}
