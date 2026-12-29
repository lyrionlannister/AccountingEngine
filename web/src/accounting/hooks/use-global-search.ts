import { useEffect, useMemo, useState } from 'react'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { invoiceStatus } from '../../invoicing/utils/invoice-status'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import { buildPath } from '../../lib/utils/build-path'
import { accountTypeLabels } from '../constants/account-labels'
import {
  GLOBAL_SEARCH_DEBOUNCE_MS,
  GLOBAL_SEARCH_LIMIT,
  GLOBAL_SEARCH_MIN_LENGTH,
} from '../constants/global-search'
import { journalEntryStatusLabels } from '../constants/journal-entry-labels'
import type { GlobalSearchItem, GlobalSearchResult } from '../types/global-search'
import { formatDate } from '../utils/formatters'

/**
 * Búsqueda global con debounce: lo que se escribe no pide al API hasta que pasan
 * GLOBAL_SEARCH_DEBOUNCE_MS sin teclas, y con menos de GLOBAL_SEARCH_MIN_LENGTH caracteres ni se pide.
 * La petición va por useApiQuery, así hereda la empresa activa, la cancelación al cambiar de texto o de
 * empresa y el aviso de sesión vencida. Los grupos se aplanan a filas con título y detalle ya en la
 * terminología del país (comprobantes y PUC en Colombia) para pintarlas y recorrerlas con teclado.
 */
export const useGlobalSearch = (open: boolean) => {
  const { company, terms } = useActiveCompany()
  const countryCode = company?.countryCode
  const [query, setQuery] = useState('')
  const [debouncedQuery, setDebouncedQuery] = useState('')

  useEffect(() => {
    const timer = setTimeout(() => setDebouncedQuery(query.trim()), GLOBAL_SEARCH_DEBOUNCE_MS)
    return () => clearTimeout(timer)
  }, [query])

  const searching = open && debouncedQuery.length >= GLOBAL_SEARCH_MIN_LENGTH
  const result = useApiQuery<GlobalSearchResult>(
    searching ? buildPath('/search', { q: debouncedQuery, limit: GLOBAL_SEARCH_LIMIT }) : null,
  )

  // Solo vale la respuesta del texto ya buscado: si la persona siguió escribiendo, no se pintan
  // resultados de un texto anterior como si fueran del actual.
  const data =
    searching && result.data && result.data.query === debouncedQuery ? result.data : null

  const groups = useMemo<{ label: string; items: GlobalSearchItem[] }[]>(() => {
    if (!data) return []
    const entryStatus = journalEntryStatusLabels(terms)
    const accountTypes = accountTypeLabels(terms)
    const all = [
      {
        label: terms.entries,
        items: data.journalEntries.map((e) => ({
          key: `entry-${e.publicId}`,
          group: terms.entries,
          title: `${e.voucherTypeCode}${e.sequenceNumber !== null ? ` ${e.sequenceNumber}` : ''} · ${e.description}`,
          detail: `${formatDate(e.entryDate, countryCode)} · ${entryStatus[e.status] ?? e.status}${e.sourceReference ? ` · ${e.sourceReference}` : ''}`,
          link: e.link,
        })),
      },
      {
        label: terms.chartOfAccounts,
        items: data.accounts.map((a) => ({
          key: `account-${a.publicId}`,
          group: terms.chartOfAccounts,
          title: `${a.code} · ${a.name}`,
          detail: `${accountTypes[a.type] ?? a.type}${a.allowsPosting ? ' · admite movimientos' : ' · agrupación'}${a.isActive ? '' : ' · inactiva'}`,
          link: a.link,
        })),
      },
      {
        label: terms.thirdParties,
        items: data.parties.map((p) => ({
          key: `party-${p.publicId}`,
          group: terms.thirdParties,
          title: p.name,
          detail: `${p.code}${p.isActive ? '' : ' · inactivo'}`,
          link: p.link,
        })),
      },
      {
        label: 'Facturas',
        items: data.invoices.map((i) => ({
          key: `invoice-${i.publicId}`,
          group: 'Facturas',
          title: `${i.officialNumber ?? (i.consecutive !== null ? `${i.series}-${i.consecutive}` : i.series || 'Sin número')} · ${i.receiverName}`,
          detail: `${i.receiverTaxId} · ${invoiceStatus({ status: i.status, awaitingProvider: false, cancellationPending: false }).label}`,
          link: i.link,
        })),
      },
    ]
    return all.filter((g) => g.items.length > 0)
  }, [data, terms, countryCode])

  const items = useMemo(() => groups.flatMap((g) => g.items), [groups])

  return {
    query,
    setQuery,
    groups,
    items,
    /** Hay texto suficiente y la respuesta de ese texto aún no llega. */
    loading: searching && data === null && result.error === null,
    error: searching ? result.error : null,
    reload: result.reload,
    /** Ya se buscó un texto válido y no hubo ninguna coincidencia. */
    empty: data !== null && items.length === 0,
    tooShort: query.trim().length > 0 && query.trim().length < GLOBAL_SEARCH_MIN_LENGTH,
  }
}
