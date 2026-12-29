import { useState } from 'react'
import type { FormEvent } from 'react'
import { useAuth } from '../../auth/hooks/use-auth'
import { Card } from '../../layout/components/card'
import { ApiError } from '../../lib/http'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import { useActiveCompany } from '../hooks/use-active-company'
import { renameCompany } from '../utils/companies-api'
import { isAdmin } from '../utils/role-permissions'

/**
 * Datos básicos de la empresa: solo el nombre, y solo un Admin. El país y la moneda base no se editan;
 * los datos fiscales del emisor viven en Facturación, no aquí.
 */
export const CompanyNameCard = () => {
  const { activeCompany } = useAuth()
  const { company } = useActiveCompany()
  const admin = isAdmin(activeCompany)

  if (!admin || !company || !activeCompany) return null

  // La key remonta el formulario cuando llega el detalle de la empresa, para partir de su nombre.
  return <CompanyNameForm key={company.publicId} companyPublicId={activeCompany.companyPublicId} initialName={company.name} />
}

const CompanyNameForm = ({ companyPublicId, initialName }: { companyPublicId: string; initialName: string }) => {
  const { openCompany } = useAuth()
  const [name, setName] = useState(initialName)
  const [submitting, setSubmitting] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [saved, setSaved] = useState(false)
  // Nombre ya guardado en esta visita: el detalle de la empresa activa se lee una vez y puede quedar
  // con el nombre anterior hasta recargar; la sesión sí se refresca al guardar.
  const [savedName, setSavedName] = useState<string | null>(null)

  const dirty = name.trim() !== '' && name.trim() !== (savedName ?? initialName)

  const onSubmit = async (e: FormEvent) => {
    e.preventDefault()
    if (!dirty || submitting) return
    setSubmitting(true)
    setError(null)
    setSaved(false)
    try {
      const renamed = await renameCompany(companyPublicId, name.trim())
      setSavedName(renamed.name)
      // Refresca las empresas de la sesión para que el nombre nuevo se vea en toda la pantalla.
      await openCompany(companyPublicId)
      setSaved(true)
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo guardar el nombre. Intenta de nuevo.')
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <Card title="Datos de la empresa" description="Solo el nombre. El país y la moneda base no se editan; los datos fiscales están en Facturación.">
      <form className="grid max-w-150 gap-3.5" onSubmit={onSubmit} noValidate>
        {error && <Alert tone="error">{error}</Alert>}
        {saved && !dirty && <Alert tone="success">Nombre de la empresa guardado.</Alert>}
        <Field id="company-name" label="Nombre de la empresa">
          <Input id="company-name" maxLength={200} value={name} onChange={(e) => setName(e.target.value)} />
        </Field>
        <div>
          <Button size="md" variant="primary" type="submit" loading={submitting} disabled={!dirty}>
            Guardar nombre
          </Button>
        </div>
      </form>
    </Card>
  )
}
