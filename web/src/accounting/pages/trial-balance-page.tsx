import { CalendarRange, CheckCircle2, TriangleAlert } from 'lucide-react'
import { DataPanel } from '../../layout/components/data-panel'
import { PageTitle } from '../../layout/components/page-title'
import { QueryBoundary } from '../../layout/components/query-boundary'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import { useQueryParams } from '../../lib/hooks/use-query-params'
import { buildPath } from '../../lib/utils/build-path'
import { Badge } from '../../ui/components/badge'
import { EmptyState } from '../../ui/components/empty-state'
import { Field } from '../../ui/components/field'
import { Select } from '../../ui/components/select'
import { Pagination } from '../../ui/components/pagination'
import { ExportButtons } from '../components/export-buttons'
import { BOOK_AMOUNT_CELL, BOOK_AMOUNT_HEAD } from '../constants/book-table-styles'
import { TRIAL_BALANCE_PAGE_SIZE } from '../constants/page-sizes'
import { useCurrentPeriod } from '../hooks/use-current-period'
import type { TrialBalanceResult } from '../types/trial-balance'
import { formatBalanceCents, formatCents, formatDateTime, toCents } from '../utils/formatters'
import { baseCurrencyForCountry } from '../utils/locale'

export const TrialBalancePage = () => {
  const { company, terms } = useActiveCompany()
  const countryCode = company?.countryCode
  const { current, periods, setCurrent, loading: periodsLoading } = useCurrentPeriod()
  const { page, setPage } = useQueryParams()

  const { data, error, loading, reload } = useApiQuery<TrialBalanceResult>(
    current ? buildPath('/trial-balance', { period: current.publicId, page, pageSize: TRIAL_BALANCE_PAGE_SIZE }) : null,
  )

  if (!current && !periodsLoading) {
    return (
      <EmptyState
        icon={<CalendarRange className="size-5" aria-hidden />}
        title="Sin períodos"
        description={`Crea un período contable para ver su ${terms.trialBalanceShort.toLowerCase()}.`}
      />
    )
  }

  const totals = data?.totals
  const calculatedAt = data?.items.map((l) => l.calculatedAt).filter(Boolean).sort()[0]
  const balanced = totals ? toCents(totals.debitTotal) === toCents(totals.creditTotal) : true

  return (
    <div className="grid content-start gap-5">
      <PageTitle
        section="Libros"
        title={terms.trialBalance}
        description={`${current?.name ?? ''} · importes en ${baseCurrencyForCountry(countryCode)} · saldo inicial y movimientos contabilizados por cuenta. El saldo inicial incluye ${terms.openingWithArticle} y lo que arrastran los períodos anteriores.`}
      />

      <DataPanel
        toolbar={
          <>
            <Field id="trial-balance-period" label="Período" className="w-44">
              <Select id="trial-balance-period" value={current?.publicId ?? ''} onChange={(e) => setCurrent(e.target.value)}>
                {periods.map((p) => (
                  <option key={p.publicId} value={p.publicId}>
                    {p.name}
                  </option>
                ))}
              </Select>
            </Field>
            <ExportButtons
              path={current ? buildPath('/trial-balance/export', { period: current.publicId }) : null}
              fileNameBase="balance-comprobacion"
              label={terms.trialBalance.toLowerCase()}
            />
          </>
        }
        footer={
          data && data.totalPages > 1 ? (
            <Pagination page={data.page} pageCount={data.totalPages} totalLabel={`${data.totalItems} cuentas`} onChange={setPage} />
          ) : undefined
        }
      >
        <QueryBoundary loading={(loading && !data) || (periodsLoading && periods.length === 0)} error={error} onRetry={reload}>
          {data && (
            <div className="overflow-x-auto">
              <table className="w-full border-collapse font-body text-[12.5px]">
                <thead>
                  <tr className="font-mono text-[10.5px] tracking-wider text-zone-text uppercase">
                    <th className="border-y border-line bg-bg px-3 py-2.5 pl-4.5 text-left font-medium">Cuenta</th>
                    <th className={BOOK_AMOUNT_HEAD}>Saldo inicial</th>
                    <th className={BOOK_AMOUNT_HEAD}>{terms.debit}</th>
                    <th className={BOOK_AMOUNT_HEAD}>{terms.credit}</th>
                    <th className={`${BOOK_AMOUNT_HEAD} pr-4.5`}>Saldo final</th>
                  </tr>
                </thead>
                <tbody>
                  {data.items.map((l) => {
                    const openingCents = toCents(l.openingDebit) - toCents(l.openingCredit)
                    const finalCents = openingCents + toCents(l.debitTotal) - toCents(l.creditTotal)
                    return (
                      <tr key={l.accountPublicId} className="hover:bg-row-hover">
                        <td className="border-b border-line px-3 py-2.5 pl-4.5">
                          <span className="font-mono tabular-nums text-muted">{l.accountCode}</span>{' '}
                          <span className="text-text">{l.accountName}</span>
                        </td>
                        <td className={BOOK_AMOUNT_CELL}>{formatBalanceCents(openingCents, countryCode)}</td>
                        <td className={BOOK_AMOUNT_CELL}>{formatCents(toCents(l.debitTotal), countryCode)}</td>
                        <td className={BOOK_AMOUNT_CELL}>{formatCents(toCents(l.creditTotal), countryCode)}</td>
                        <td className={`${BOOK_AMOUNT_CELL} pr-4.5`}>{formatBalanceCents(finalCents, countryCode)}</td>
                      </tr>
                    )
                  })}
                </tbody>
                {totals && (
                  <tfoot>
                    <tr className="font-semibold">
                      <td className="px-3 py-3 pl-4.5">
                        <span className="mr-2">Totales del período</span>
                        {balanced ? (
                          <Badge tone="success" icon={<CheckCircle2 className="size-3" aria-hidden />}>
                            {terms.balanced}
                          </Badge>
                        ) : (
                          <Badge tone="error" icon={<TriangleAlert className="size-3" aria-hidden />}>
                            {terms.unbalanced}
                          </Badge>
                        )}
                      </td>
                      <td data-testid="trial-total-opening" className="border-b-[3px] border-double border-text px-3 py-3 text-right font-mono tabular-nums whitespace-nowrap">
                        {formatBalanceCents(toCents(totals.openingDebit) - toCents(totals.openingCredit), countryCode)}
                      </td>
                      <td data-testid="trial-total-debit" className="border-b-[3px] border-double border-text px-3 py-3 text-right font-mono tabular-nums whitespace-nowrap">
                        {formatCents(toCents(totals.debitTotal), countryCode)}
                      </td>
                      <td data-testid="trial-total-credit" className="border-b-[3px] border-double border-text px-3 py-3 text-right font-mono tabular-nums whitespace-nowrap">
                        {formatCents(toCents(totals.creditTotal), countryCode)}
                      </td>
                      <td className="border-b-[3px] border-double border-text px-3 py-3 pr-4.5 text-right font-mono tabular-nums whitespace-nowrap">
                        {formatBalanceCents(
                          toCents(totals.openingDebit) - toCents(totals.openingCredit) + toCents(totals.debitTotal) - toCents(totals.creditTotal),
                          countryCode,
                        )}
                      </td>
                    </tr>
                  </tfoot>
                )}
              </table>
            </div>
          )}
        </QueryBoundary>
      </DataPanel>
      {calculatedAt && <p className="text-sm text-muted">Saldos calculados el {formatDateTime(calculatedAt, countryCode)}.</p>}
    </div>
  )
}
