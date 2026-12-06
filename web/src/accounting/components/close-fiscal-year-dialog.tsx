import { useState } from 'react'
import { useAuth } from '../../auth/hooks/use-auth'
import { ApiError } from '../../lib/http'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import type { PagedResult } from '../../lib/types/paged-result'
import { buildPath } from '../../lib/utils/build-path'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import { Dialog } from '../../ui/components/dialog'
import { Field } from '../../ui/components/field'
import { Select } from '../../ui/components/select'
import { CATALOG_PAGE_SIZE } from '../constants/page-sizes'
import type { CloseFiscalYearDialogProps } from '../props/close-fiscal-year-dialog-props'
import type { Account } from '../types/account'
import type { VoucherType } from '../types/voucher-type'
import { closeFiscalYear } from '../utils/journal-api'

/**
 * Cierre de un ejercicio: lleva a cero ingresos y gastos con pólizas fechadas el 31 de diciembre, pasa el resultado a
 * la cuenta de utilidad acumulada y cierra el período de diciembre. Un ejercicio cerrado no se reabre.
 */
export const CloseFiscalYearDialog = ({ years, onClose, onClosed }: CloseFiscalYearDialogProps) => {
  const { accessToken, activeCompany } = useAuth()
  const catalog = { pageSize: CATALOG_PAGE_SIZE, isActive: 'true' }
  const { data: accountsPage } = useApiQuery<PagedResult<Account>>(buildPath('/accounts', catalog))
  const { data: voucherTypesPage } = useApiQuery<PagedResult<VoucherType>>(buildPath('/voucher-types', catalog))

  const equityAccounts = (accountsPage?.items ?? []).filter((a) => a.type === 'Equity' && a.allowsPosting)
  const automaticTypes = (voucherTypesPage?.items ?? []).filter((v) => v.numberingMode === 'Automatic')

  const [year, setYear] = useState('')
  const [accountId, setAccountId] = useState('')
  const [voucherTypeId, setVoucherTypeId] = useState('')
  const [submitting, setSubmitting] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const effectiveYear = year || String(years[0] ?? '')
  const effectiveAccountId = accountId || equityAccounts[0]?.publicId || ''
  const effectiveVoucherTypeId = voucherTypeId || automaticTypes[0]?.publicId || ''
  const canSubmit = !submitting && Boolean(effectiveYear && effectiveAccountId && effectiveVoucherTypeId)

  const onConfirm = async () => {
    if (!canSubmit || !accessToken || !activeCompany) return
    setSubmitting(true)
    setError(null)
    try {
      await closeFiscalYear(
        activeCompany.companyPublicId,
        { year: Number(effectiveYear), retainedEarningsAccountPublicId: effectiveAccountId, voucherTypePublicId: effectiveVoucherTypeId },
        accessToken,
      )
      onClosed()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo cerrar el ejercicio. Intenta de nuevo.')
      setSubmitting(false)
    }
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title="Cerrar ejercicio"
      description="Año calendario completo."
      footer={
        <>
          <Button size="md" variant="secondary" onClick={onClose}>
            Cancelar
          </Button>
          <Button size="md" variant="danger" loading={submitting} disabled={!canSubmit} onClick={onConfirm}>
            Cerrar ejercicio
          </Button>
        </>
      }
    >
      {error && <Alert tone="error">{error}</Alert>}
      <Field id="fiscal-year" label="Ejercicio">
        <Select id="fiscal-year" value={effectiveYear} onChange={(e) => setYear(e.target.value)}>
          {years.map((y) => (
            <option key={y} value={y}>
              {y}
            </option>
          ))}
        </Select>
      </Field>
      <Field id="fiscal-year-retained" label="Cuenta de utilidad acumulada" help="Cuenta de capital que recibe el resultado del año.">
        <Select id="fiscal-year-retained" value={effectiveAccountId} onChange={(e) => setAccountId(e.target.value)}>
          {equityAccounts.map((a) => (
            <option key={a.publicId} value={a.publicId}>
              {a.code} · {a.name}
            </option>
          ))}
        </Select>
      </Field>
      <Field id="fiscal-year-voucher-type" label="Tipo de comprobante" help="Las pólizas de cierre se numeran solas.">
        <Select id="fiscal-year-voucher-type" value={effectiveVoucherTypeId} onChange={(e) => setVoucherTypeId(e.target.value)}>
          {automaticTypes.map((v) => (
            <option key={v.publicId} value={v.publicId}>
              {v.code} · {v.name}
            </option>
          ))}
        </Select>
      </Field>
      <Alert tone="warning">
        Los demás períodos del año deben estar cerrados. El cierre registra las pólizas en diciembre y cierra ese período. Un
        ejercicio cerrado no se reabre.
      </Alert>
    </Dialog>
  )
}
