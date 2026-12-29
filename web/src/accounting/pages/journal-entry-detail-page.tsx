import { useState } from 'react'
import { ArrowLeft, CheckCircle2, Pencil, Trash2, Undo2 } from 'lucide-react'
import { Link, useParams } from 'react-router'
import { useAuth } from '../../auth/hooks/use-auth'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { canPostEntries } from '../../companies/utils/role-permissions'
import { DataPanel } from '../../layout/components/data-panel'
import { PageTitle } from '../../layout/components/page-title'
import { QueryBoundary } from '../../layout/components/query-boundary'
import { ApiError } from '../../lib/http'
import { useApiCatalog } from '../../lib/hooks/use-api-catalog'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import type { PagedResult } from '../../lib/types/paged-result'
import { buildPath } from '../../lib/utils/build-path'
import { Card } from '../../layout/components/card'
import { auditOperationLabels } from '../constants/audit-labels'
import type { AuditTrailEntry } from '../types/audit-trail'
import { actorLabel } from '../utils/actor-label'
import { Alert } from '../../ui/components/alert'
import { Badge } from '../../ui/components/badge'
import { Input } from '../../ui/components/input'
import { EmptyState } from '../../ui/components/empty-state'
import { BUTTON_BASE, BUTTON_SIZE_CLASSES, BUTTON_VARIANT_CLASSES } from '../../ui/constants/button-styles'
import { JournalLinesTable } from '../components/journal-lines-table'
import { ReverseEntryDialog } from '../components/reverse-entry-dialog'
import { Button } from '../../ui/components/button'
import { journalEntryStatusLabels, JOURNAL_ENTRY_STATUS_TONES } from '../constants/journal-entry-labels'
import type { JournalEntryDetail } from '../types/journal-entry'
import type { VoucherType } from '../types/voucher-type'
import { postJournalEntryDraft, voidJournalEntryDraft } from '../utils/journal-api'
import { formatDate, formatDateTime } from '../utils/formatters'

export const JournalEntryDetailPage = () => {
  const { publicId } = useParams()
  const { terms } = useActiveCompany()
  const { activeCompany } = useAuth()
  const { userId: currentUser } = useAuth()
  const [reversing, setReversing] = useState(false)
  const [draftAction, setDraftAction] = useState<'post' | 'void' | null>(null)
  const [draftError, setDraftError] = useState<string | null>(null)
  const [folio, setFolio] = useState('')
  const voucherTypes = useApiCatalog<VoucherType>('/voucher-types')
  const { data, error, loading, reload } = useApiQuery<JournalEntryDetail>(publicId ? `/journal-entries/${encodeURIComponent(publicId)}` : null)
  // Si el historial falla, la póliza se sigue mostrando: es información complementaria.
  const history = useApiQuery<PagedResult<AuditTrailEntry>>(publicId ? buildPath('/audit-trail', { entry: publicId, pageSize: 50 }) : null)

  const manualNumbering =
    data?.status === 'Draft' &&
    voucherTypes.items.find((v) => v.publicId === data.voucherTypePublicId)?.numberingMode === 'Manual'
  const folioValid = !manualNumbering || /^[1-9]\d{0,17}$/.test(folio.trim())

  const runDraftAction = async (action: 'post' | 'void') => {
    if (!data || !activeCompany || draftAction) return
    setDraftAction(action)
    setDraftError(null)
    try {
      if (action === 'post') {
        await postJournalEntryDraft(activeCompany.companyPublicId, data.publicId, {
          ...(manualNumbering ? { sequenceNumber: Number(folio.trim()) } : {}),
        })
      } else {
        await voidJournalEntryDraft(activeCompany.companyPublicId, data.publicId)
      }
      reload()
      history.reload()
    } catch (err) {
      setDraftError(
        err instanceof ApiError
          ? err.message
          : action === 'post'
            ? 'No se pudo contabilizar el borrador. Intenta de nuevo.'
            : 'No se pudo descartar el borrador. Intenta de nuevo.',
      )
    } finally {
      setDraftAction(null)
    }
  }

  const backLink = (
    <Link to="/polizas" className={`${BUTTON_BASE} ${BUTTON_VARIANT_CLASSES.secondary} ${BUTTON_SIZE_CLASSES.md} no-underline`}>
      <ArrowLeft className="size-3.5" aria-hidden />
      Volver a {terms.entries.toLowerCase()}
    </Link>
  )

  if (error?.status === 404) {
    return (
      <EmptyState
        icon={<Undo2 className="size-5" aria-hidden />}
        title={terms.entryNotFound}
        description="No existe en la empresa activa o el enlace es incorrecto."
        actions={backLink}
      />
    )
  }

  return (
    <QueryBoundary loading={loading && !data} error={error} onRetry={reload}>
      {data && (
        <div className="grid content-start gap-5">
          <PageTitle
            section={terms.entries}
            title={`${terms.entry} ${data.voucherTypeCode} ${data.sequenceNumber ?? ''}`.trim()}
            description={data.description}
            actions={
              <>
                {data.status === 'Draft' && canPostEntries(activeCompany) && (
                  <>
                    <Link
                      to={`/polizas/nueva?borrador=${data.publicId}`}
                      className={`${BUTTON_BASE} ${BUTTON_VARIANT_CLASSES.secondary} ${BUTTON_SIZE_CLASSES.md} no-underline`}
                    >
                      <Pencil className="size-3.5" aria-hidden />
                      Editar borrador
                    </Link>
                    {manualNumbering && (
                      <div className="w-28">
                        <Input
                          aria-label={terms.sequence}
                          placeholder={terms.sequence}
                          inputMode="numeric"
                          mono
                          value={folio}
                          invalid={Boolean(folio) && !folioValid}
                          onChange={(e) => setFolio(e.target.value)}
                        />
                      </div>
                    )}
                    <Button
                      size="md"
                      variant="primary"
                      disabled={!folioValid}
                      loading={draftAction === 'post'}
                      onClick={() => runDraftAction('post')}
                    >
                      <CheckCircle2 className="size-3.5" aria-hidden />
                      Contabilizar
                    </Button>
                    <Button
                      size="md"
                      variant="secondary"
                      loading={draftAction === 'void'}
                      onClick={() => runDraftAction('void')}
                    >
                      <Trash2 className="size-3.5" aria-hidden />
                      Descartar
                    </Button>
                  </>
                )}
                {data.status === 'Posted' && canPostEntries(activeCompany) && (
                  <Button size="md" variant="secondary" onClick={() => setReversing(true)}>
                    <Undo2 className="size-3.5" aria-hidden />
                    {terms.reverseVerb}
                  </Button>
                )}
                {backLink}
              </>
            }
          />
          {reversing && <ReverseEntryDialog entry={data} open onClose={() => setReversing(false)} />}
          {draftError && <Alert tone="error">{draftError}</Alert>}
          {data.status === 'Draft' && (
            <Alert tone="warning">
              Este comprobante está en borrador: todavía no afecta saldos ni tiene consecutivo. Contabilízalo cuando
              cuadre o descártalo si ya no va.
            </Alert>
          )}

          <dl className="grid grid-cols-2 gap-x-6 gap-y-3 rounded-md border border-line bg-surface p-4.5 text-[12.5px] shadow-card md:grid-cols-4">
            <div>
              <dt className="text-muted">Fecha</dt>
              <dd className="tabular-nums text-text">{formatDate(data.entryDate)}</dd>
            </div>
            <div>
              <dt className="text-muted">Período</dt>
              <dd className="text-text">{data.accountingPeriodName}</dd>
            </div>
            <div>
              <dt className="text-muted">Estado</dt>
              <dd>
                <Badge tone={JOURNAL_ENTRY_STATUS_TONES[data.status]}>{journalEntryStatusLabels(terms)[data.status]}</Badge>
              </dd>
            </div>
            <div>
              <dt className="text-muted">{terms.postedStatus}</dt>
              <dd className="tabular-nums text-text">{data.postedAt ? formatDate(data.postedAt.slice(0, 10)) : '—'}</dd>
            </div>
            {(data.sourceModule || data.sourceReference) && (
              <div className="col-span-2">
                <dt className="text-muted">Origen</dt>
                <dd className="font-mono text-text">{[data.sourceModule, data.sourceReference].filter(Boolean).join(' · ')}</dd>
              </div>
            )}
            {data.reversalOfEntryPublicId && (
              <div className="col-span-2">
                <dt className="text-muted">{terms.reversalNoun} de</dt>
                <dd>
                  <Link to={`/polizas/${data.reversalOfEntryPublicId}`} className="text-primary underline-offset-2 hover:underline">
                    Ver {terms.entry.toLowerCase()} original
                  </Link>
                </dd>
              </div>
            )}
          </dl>

          <DataPanel>
            <JournalLinesTable lines={data.lines} />
          </DataPanel>

          {(history.data?.items ?? []).length > 0 && (
            <Card title="Historial" description={`Operaciones registradas en la auditoría.${history.data && history.data.totalItems > history.data.items.length ? ` Mostrando ${history.data.items.length} de ${history.data.totalItems}.` : ''}`}>
              <ul className="grid divide-y divide-line text-[12.5px]">
                {history.data!.items.map((h) => (
                  <li key={h.publicId} className="flex flex-wrap gap-3 py-2">
                    <span className="tabular-nums text-muted">{formatDateTime(h.occurredAt)}</span>
                    <span className="text-text">{auditOperationLabels(terms)[h.operation] ?? h.operation}</span>
                    <span className="text-muted">por {actorLabel(h.actor, currentUser).replace(/^Tú$/, 'ti')}</span>
                  </li>
                ))}
              </ul>
            </Card>
          )}
        </div>
      )}
    </QueryBoundary>
  )
}
