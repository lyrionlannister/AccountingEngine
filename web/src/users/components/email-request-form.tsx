import { useState } from 'react'
import type { FormEvent } from 'react'
import { useSubmit } from '../../lib/hooks/use-submit'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import type { EmailRequestFormProps } from '../props/email-request-form-props'

/** Pide un correo y envía un enlace. La respuesta es neutra: no revela si el correo tiene cuenta. */
export const EmailRequestForm = ({ submitLabel, onRequest }: EmailRequestFormProps) => {
  const { submitting, error, fieldError, run } = useSubmit()
  const [email, setEmail] = useState('')
  const [message, setMessage] = useState<string | null>(null)

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!email.trim() || submitting) return
    setMessage(null)
    const response = await run(() => onRequest(email.trim()))
    if (response) setMessage(response.message)
  }

  return (
    <form className="grid gap-4" onSubmit={submit} noValidate>
      {error && <Alert tone="error">{error}</Alert>}
      <div role="status" className="empty:-mb-4">{message && <Alert tone="success">{message}</Alert>}</div>
      <Field id="request-email" label="Correo" tone={fieldError('email') ? 'error' : 'default'} help={fieldError('email')}>
        <Input
          id="request-email"
          type="email"
          autoComplete="username"
          maxLength={320}
          invalid={Boolean(fieldError('email'))}
          value={email}
          onChange={(e) => setEmail(e.target.value)}
        />
      </Field>
      <Button type="submit" variant="primary" loading={submitting} disabled={!email.trim()}>
        {submitLabel}
      </Button>
    </form>
  )
}
