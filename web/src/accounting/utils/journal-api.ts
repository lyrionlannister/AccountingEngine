import { ApiError, getJson, postJson, putJson } from '../../lib/http'
import type { Account } from '../types/account'
import type { PeriodReopenRequestResult } from '../types/audit-trail'
import type {
  JournalEntryWriteResult,
  PostJournalEntryBody,
  PostJournalEntryDraftBody,
  ReverseJournalEntryBody,
  SaveJournalEntryDraftBody,
} from '../types/journal-entry-request'
import type { CloseFiscalYearBody, FiscalYearClosing } from '../types/fiscal-year-closing'
import type { PeriodCloseChecklist } from '../types/period-close-checklist'
import type { CorrectOpeningBody, CreateOpeningBody, OpeningBalance } from '../types/opening'

export const postJournalEntry = (companyPublicId: string, body: PostJournalEntryBody) =>
  postJson<JournalEntryWriteResult>(`/companies/${companyPublicId}/journal-entries`, body)

export const createJournalEntryDraft = (companyPublicId: string, body: SaveJournalEntryDraftBody) =>
  postJson<JournalEntryWriteResult>(`/companies/${companyPublicId}/journal-entries/drafts`, body)

export const updateJournalEntryDraft = (companyPublicId: string, entryPublicId: string, body: SaveJournalEntryDraftBody) =>
  putJson<JournalEntryWriteResult>(`/companies/${companyPublicId}/journal-entries/drafts/${entryPublicId}`, body)

export const postJournalEntryDraft = (
  companyPublicId: string,
  entryPublicId: string,
  body: PostJournalEntryDraftBody = {},
) => postJson<JournalEntryWriteResult>(`/companies/${companyPublicId}/journal-entries/${entryPublicId}/post`, body)

export const voidJournalEntryDraft = (companyPublicId: string, entryPublicId: string) =>
  postJson<JournalEntryWriteResult>(`/companies/${companyPublicId}/journal-entries/${entryPublicId}/void`)

export const reverseJournalEntry = (
  companyPublicId: string,
  entryPublicId: string,
  body: ReverseJournalEntryBody,
) => postJson<JournalEntryWriteResult>(`/companies/${companyPublicId}/journal-entries/${entryPublicId}/reversal`, body)

export const closeAccountingPeriod = (companyPublicId: string, periodPublicId: string) =>
  postJson(`/companies/${companyPublicId}/accounting-periods/${periodPublicId}/closure`)

/** Checklist guiado previo al cierre: bloqueantes (las reglas del cierre) y avisos por resolver. */
export const getPeriodCloseChecklist = (companyPublicId: string, periodPublicId: string) =>
  getJson<PeriodCloseChecklist>(`/companies/${companyPublicId}/accounting-periods/${periodPublicId}/close-checklist`)

export const postOpening = (companyPublicId: string, body: CreateOpeningBody) =>
  postJson<OpeningBalance[]>(`/companies/${companyPublicId}/opening-balances`, body)

export const correctOpening = (companyPublicId: string, body: CorrectOpeningBody) =>
  putJson<OpeningBalance[]>(`/companies/${companyPublicId}/opening-balances`, body)

export const closeFiscalYear = (companyPublicId: string, body: CloseFiscalYearBody) =>
  postJson<FiscalYearClosing>(`/companies/${companyPublicId}/fiscal-year-closings`, body)

/**
 * Vuelve a consultar las cuentas justo antes de enviar: otra persona pudo desactivarlas (o quitarles los movimientos)
 * mientras se capturaba. Devuelve las que ya no se pueden usar (vacío si todas siguen bien). Una
 * cuenta que ya no existe cuenta como no disponible; cualquier otro error se propaga para que se muestre.
 */
export const findUnavailableAccounts = async (
  companyPublicId: string,
  accounts: { publicId: string; label: string }[],
): Promise<{ publicId: string; label: string }[]> => {
  const unique = [...new Map(accounts.map((a) => [a.publicId, a])).values()]
  const checks = await Promise.all(
    unique.map(async (a) => {
      try {
        const current = await getJson<Account>(`/companies/${companyPublicId}/accounts/${encodeURIComponent(a.publicId)}`)
        return current.isActive && current.allowsPosting ? null : a
      } catch (err) {
        if (err instanceof ApiError && err.status === 404) return a
        throw err
      }
    }),
  )
  return checks.filter((a) => a !== null)
}

export const requestPeriodReopen = (companyPublicId: string, periodPublicId: string, reason: string) =>
  postJson<PeriodReopenRequestResult>(`/companies/${companyPublicId}/accounting-periods/${periodPublicId}/reopen-requests`, { reason })

export const resolvePeriodReopen = (companyPublicId: string, requestPublicId: string, approve: boolean, notes: string | null) =>
  postJson<PeriodReopenRequestResult>(`/companies/${companyPublicId}/period-reopen-requests/${requestPublicId}/resolution`, { approve, notes })
