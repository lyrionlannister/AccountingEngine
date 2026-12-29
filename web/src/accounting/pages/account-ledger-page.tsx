import { useMemo } from 'react'
import { BookOpen } from 'lucide-react'
import { Link, useNavigate } from 'react-router'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { DataPanel } from '../../layout/components/data-panel'
import { PageTitle } from '../../layout/components/page-title'
import { QueryBoundary } from '../../layout/components/query-boundary'
import { useApiCatalog } from '../../lib/hooks/use-api-catalog'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import { useQueryParams } from '../../lib/hooks/use-query-params'
import { buildPath } from '../../lib/utils/build-path'
import { Combobox } from '../../ui/components/combobox'
import { EmptyState } from '../../ui/components/empty-state'
import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import { Pagination } from '../../ui/components/pagination'
import { CatalogLoadAlert } from '../components/catalog-load-alert'
import { ExportButtons } from '../components/export-buttons'
import { BOOK_AMOUNT_CELL, BOOK_AMOUNT_HEAD } from '../constants/book-table-styles'
import { LEDGER_PAGE_SIZE } from '../constants/page-sizes'
import { useCurrentPeriod } from '../hooks/use-current-period'
import type { Account } from '../types/account'
import type { AccountLedgerResult } from '../types/account-ledger'
import { catalogOptions } from '../utils/catalog-options'
import { formatBalanceCents, formatCents, formatDate, toCents } from '../utils/formatters'
import { baseCurrencyForCountry } from '../utils/locale'

/**
 * Libro mayor de una cuenta (zona Libros): movimientos contabilizados en orden cronológico con saldo
 * acumulado. El rango por defecto es el período en curso; el saldo inicial arrastra la apertura y los
 * movimientos anteriores al rango, y el acumulado no se reinicia al paginar.
 */
export const AccountLedgerPage = () => {
  const navigate = useNavigate()
  const { company, terms } = useActiveCompany()
  const countryCode = company?.countryCode
  const { current } = useCurrentPeriod()
  const { get, page, setFilter, setPage } = useQueryParams()

  const account = get('account')
  // Sin rango en la URL, el período en curso; la URL puede fijar otro.
  const from = get('from') || current?.startDate || ''
  const to = get('to') || current?.endDate || ''
  const rangeInvalid = Boolean(from && to && from > to)

  const accounts = useApiCatalog<Account>('/accounts')
  const accountOptions = useMemo(
    () => catalogOptions(accounts.items.filter((a) => a.allowsPosting)),
    [accounts.items],
  )

  const { data, error, loading, reload } = useApiQuery<AccountLedgerResult>(
    account && !rangeInvalid
      ? buildPath(`/accounts/${account}/ledger`, { from, to, page, pageSize: LEDGER_PAGE_SIZE })
      : null,
  )

  const totals = data?.totals
  const currency = totals?.currencyCode ?? baseCurrencyForCountry(countryCode)

  return (
    <div className="grid content-start gap-5">
      <PageTitle
        section="Libros"
        title="Libro mayor"
        description={`Movimientos contabilizados por cuenta, en ${currency}, con saldo acumulado. El saldo inicial incluye ${terms.openingWithArticle} y los movimientos anteriores al rango.`}
      />

      <CatalogLoadAlert catalogs={[{ name: 'cuentas', state: accounts }]} />

      <DataPanel
        toolbar={
          <>
            <Field id="ledger-account" label={`Cuenta (${terms.accountsNav})`} className="w-72">
              <Combobox
                id="ledger-account"
                aria-label="Cuenta"
                placeholder="Busca por código o nombre"
                options={accountOptions}
                value={account}
                onChange={(value) => setFilter('account', value)}
              />
            </Field>
            <Field id="ledger-from" label="Desde" className="w-40">
              <Input id="ledger-from" type="date" value={from} onChange={(e) => setFilter('from', e.target.value)} />
            </Field>
            <Field
              id="ledger-to"
              label="Hasta"
              className="w-40"
              tone={rangeInvalid ? 'error' : 'default'}
              help={rangeInvalid ? '"Hasta" es anterior a "Desde".' : undefined}
            >
              <Input id="ledger-to" type="date" value={to} invalid={rangeInvalid} onChange={(e) => setFilter('to', e.target.value)} />
            </Field>
            <ExportButtons
              path={account && !rangeInvalid ? buildPath(`/accounts/${account}/ledger/export`, { from, to }) : null}
              fileNameBase="libro-mayor"
              label="libro mayor"
            />
          </>
        }
        footer={
          data && data.totalPages > 1 ? (
            <Pagination
              page={data.page}
              pageCount={data.totalPages}
              totalLabel={`${data.totalItems} movimientos`}
              onChange={setPage}
            />
          ) : data ? (
            <span className="text-[11.5px] text-muted">
              {`${data.totalItems} ${data.totalItems === 1 ? 'movimiento' : 'movimientos'}`}
            </span>
          ) : undefined
        }
      >
        {!account ? (
          <div className="px-4.5 py-6">
            <EmptyState
              icon={<BookOpen className="size-5" aria-hidden />}
              title="Elige una cuenta"
              description="Busca una cuenta del plan por código o nombre para ver su libro mayor en el rango elegido."
            />
          </div>
        ) : (
          <QueryBoundary loading={loading && !data} error={error} onRetry={reload}>
            {data && totals && (
              <>
                <div className="flex flex-wrap gap-x-8 gap-y-1 border-y border-zone/40 bg-zone/8 px-4.5 py-2.5 text-[12.5px]">
                  <span>
                    <span className="font-mono tabular-nums text-muted">{data.accountCode}</span>{' '}
                    <span className="font-medium text-text">{data.accountName}</span>
                  </span>
                  <span className="text-muted">
                    Saldo inicial{' '}
                    <span data-testid="ledger-opening" className="font-mono font-medium tabular-nums text-text">
                      {formatBalanceCents(toCents(totals.openingBalance), countryCode)}
                    </span>
                  </span>
                  <span className="text-muted">
                    Saldo final{' '}
                    <span data-testid="ledger-closing" className="font-mono font-semibold tabular-nums text-zone-text">
                      {formatBalanceCents(toCents(totals.closingBalance), countryCode)}
                    </span>
                  </span>
                </div>
                <div className="overflow-x-auto">
                  <table className="w-full border-collapse font-body text-[12.5px]">
                    <thead>
                      <tr className="font-mono text-[10.5px] tracking-wider text-zone-text uppercase">
                        <th className="border-b border-line bg-bg px-3 py-2.5 pl-4.5 text-left font-medium whitespace-nowrap">Fecha</th>
                        <th className="border-b border-line bg-bg px-3 py-2.5 text-left font-medium whitespace-nowrap">{terms.entry}</th>
                        <th className="border-b border-line bg-bg px-3 py-2.5 text-left font-medium">{terms.thirdParty}</th>
                        <th className="border-b border-line bg-bg px-3 py-2.5 text-left font-medium">Descripción</th>
                        <th className={BOOK_AMOUNT_HEAD}>{terms.debit}</th>
                        <th className={BOOK_AMOUNT_HEAD}>{terms.credit}</th>
                        <th className={`${BOOK_AMOUNT_HEAD} pr-4.5`}>Saldo</th>
                      </tr>
                    </thead>
                    <tbody>
                      {data.items.map((m) => (
                        <tr
                          key={`${m.journalEntryPublicId}-${m.lineNumber}`}
                          className="cursor-pointer hover:bg-row-hover"
                          onClick={() => navigate(`/polizas/${m.journalEntryPublicId}`)}
                        >
                          <td className="border-b border-line px-3 py-2.5 pl-4.5 whitespace-nowrap tabular-nums">
                            {formatDate(m.entryDate, countryCode)}
                          </td>
                          <td className="border-b border-line px-3 py-2.5 whitespace-nowrap">
                            <span className="font-mono text-muted">{m.voucherTypeCode}</span>{' '}
                            <Link
                              to={`/polizas/${m.journalEntryPublicId}`}
                              className="font-mono tabular-nums text-text underline-offset-2 hover:underline"
                              onClick={(e) => e.stopPropagation()}
                              aria-label={`Ver ${terms.entry.toLowerCase()} ${m.voucherTypeCode} ${m.sequenceNumber ?? ''}`}
                            >
                              {m.sequenceNumber ?? '—'}
                            </Link>
                          </td>
                          <td className="border-b border-line px-3 py-2.5">
                            {m.partyName ? (
                              <>
                                <span className="text-text">{m.partyName}</span>{' '}
                                <span className="font-mono text-[11px] text-muted">{m.partyCode}</span>
                              </>
                            ) : (
                              <span className="text-faint">—</span>
                            )}
                          </td>
                          <td className="border-b border-line px-3 py-2.5 whitespace-normal">{m.description}</td>
                          <td className={BOOK_AMOUNT_CELL}>
                            {toCents(m.debit) ? formatCents(toCents(m.debit), countryCode) : '—'}
                          </td>
                          <td className={BOOK_AMOUNT_CELL}>
                            {toCents(m.credit) ? formatCents(toCents(m.credit), countryCode) : '—'}
                          </td>
                          <td className={`${BOOK_AMOUNT_CELL} pr-4.5 font-medium`}>
                            {formatBalanceCents(toCents(m.runningBalance), countryCode)}
                          </td>
                        </tr>
                      ))}
                      {data.items.length === 0 && (
                        <tr>
                          <td colSpan={7} className="px-4.5 py-8 text-center text-muted">
                            Sin movimientos contabilizados en este rango. El saldo se mantiene en el inicial.
                          </td>
                        </tr>
                      )}
                    </tbody>
                    <tfoot>
                      <tr className="font-semibold">
                        <td colSpan={4} className="px-3 py-3 pl-4.5">
                          Totales del rango
                        </td>
                        <td
                          data-testid="ledger-total-debit"
                          className="border-b-[3px] border-double border-text px-3 py-3 text-right font-mono tabular-nums whitespace-nowrap"
                        >
                          {formatCents(toCents(totals.debitTotal), countryCode)}
                        </td>
                        <td
                          data-testid="ledger-total-credit"
                          className="border-b-[3px] border-double border-text px-3 py-3 text-right font-mono tabular-nums whitespace-nowrap"
                        >
                          {formatCents(toCents(totals.creditTotal), countryCode)}
                        </td>
                        <td className="border-b-[3px] border-double border-text px-3 py-3 pr-4.5 text-right font-mono tabular-nums whitespace-nowrap">
                          {formatBalanceCents(toCents(totals.closingBalance), countryCode)}
                        </td>
                      </tr>
                    </tfoot>
                  </table>
                </div>
              </>
            )}
          </QueryBoundary>
        )}
      </DataPanel>
    </div>
  )
}
