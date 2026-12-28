export type EmailRequestFormProps = {
  submitLabel: string
  onRequest: (email: string) => Promise<{ message: string }>
}
