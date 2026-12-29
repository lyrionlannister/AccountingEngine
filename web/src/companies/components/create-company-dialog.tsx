import { useState } from 'react'
import type { FormEvent } from 'react'
import { useNavigate } from 'react-router'
import { useAuth } from '../../auth/hooks/use-auth'
import { useSubmit } from '../../lib/hooks/use-submit'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Dialog } from '../../ui/components/dialog'
import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import type { CreateCompanyDialogProps } from '../props/create-company-dialog-props'
import type { Company } from '../types/company'
import { createCompany } from '../utils/companies-api'

/** Alta de otra empresa del mismo grupo. Al terminar se entra a ella. */
export const CreateCompanyDialog = ({ basedOnCompanyPublicId, onClose }: CreateCompanyDialogProps) => {
  const { openCompany } = useAuth()
  const navigate = useNavigate()
  const { submitting, error, fieldError, run } = useSubmit()
  const [name, setName] = useState('')
  // Versión Colombia: sin selector de país.
  const countryCode = 'CO'
  // Creada pero sin poder abrirla: el formulario desaparece para que reintentar no cree otra.
  const [unopened, setUnopened] = useState<Company | null>(null)

  const enter = async (company: Company) => {
    if (await openCompany(company.publicId)) {
      onClose()
      navigate('/panel')
    } else setUnopened(company)
  }

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!name.trim() || submitting) return
    const created = await run(() => createCompany({ name: name.trim(), countryCode, basedOnCompanyPublicId }))
    if (created) await enter(created)
  }

  if (unopened) {
    return (
      <Dialog
        open
        onClose={onClose}
        title="Nueva empresa"
        footer={
          <>
            <Button onClick={onClose}>Cerrar</Button>
            <Button variant="primary" onClick={() => void enter(unopened)}>
              Abrirla ahora
            </Button>
          </>
        }
      >
        <Alert tone="warning">{unopened.name} se creó, pero no se pudo abrir. No la crees de nuevo.</Alert>
      </Dialog>
    )
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title="Nueva empresa"
      description="Se crea en tu mismo grupo empresarial, en Colombia y con el PUC. Quedas como administrador."
      footer={
        <>
          <Button onClick={onClose}>Cancelar</Button>
          <Button variant="primary" type="submit" form="company-form" loading={submitting} disabled={!name.trim()}>
            Crear empresa
          </Button>
        </>
      }
    >
      <form id="company-form" className="grid gap-3.5" onSubmit={submit} noValidate>
        {error && <Alert tone="error">{error}</Alert>}
        <Field id="company-name" label="Nombre" tone={fieldError('name') ? 'error' : 'default'} help={fieldError('name')}>
          <Input id="company-name" maxLength={200} invalid={Boolean(fieldError('name'))} value={name} onChange={(e) => setName(e.target.value)} />
        </Field>
      </form>
    </Dialog>
  )
}
