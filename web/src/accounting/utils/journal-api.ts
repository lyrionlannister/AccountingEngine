import { ApiError, getJson, postJson } from '../../lib/http'
import type { Account } from '../types/account'
import type { PeriodReopenRequestResult } from '../types/audit-trail'
import type { JournalEntryWriteResult, PostJournalEntryBody, ReverseJournalEntryBody } from '../types/journal-entry-request'
import type { CloseFiscalYearBody, FiscalYearClosing } from '../types/fiscal-year-closing'
import type { CreateOpeningBody, OpeningBalance } from '../types/opening'

export const postJournalEntry = (companyPublicId: string, body: PostJournalEntryBody, accessToken: string) =>
  postJson<JournalEntryWriteResult>(`/companies/${companyPublicId}/journal-entries`, body, accessToken)

export const reverseJournalEntry = (
  companyPublicId: string,
  entryPublicId: string,
  body: ReverseJournalEntryBody,
  accessToken: string,
) => postJson<JournalEntryWriteResult>(`/companies/${companyPublicId}/journal-entries/${entryPublicId}/reversal`, body, accessToken)

export const closeAccountingPeriod = (companyPublicId: string, periodPublicId: string, accessToken: string) =>
  postJson(`/companies/${companyPublicId}/accounting-periods/${periodPublicId}/closure`, undefined, accessToken)

export const postOpening = (companyPublicId: string, body: CreateOpeningBody, accessToken: string) =>
  postJson<OpeningBalance[]>(`/companies/${companyPublicId}/opening-balances`, body, accessToken)

export const closeFiscalYear = (companyPublicId: string, body: CloseFiscalYearBody, accessToken: string) =>
  postJson<FiscalYearClosing>(`/companies/${companyPublicId}/fiscal-year-closings`, body, accessToken)

/**
 * Vuelve a consultar las cuentas justo antes de enviar: otra persona pudo desactivarlas (o quitarles los movimientos)
 * mientras se capturaba. Devuelve las que ya no se pueden usar (vacío si todas siguen bien). Una
 * cuenta que ya no existe cuenta como no disponible; cualquier otro error se propaga para que se muestre.
 */
export const findUnavailableAccounts = async (
  companyPublicId: string,
  accounts: { publicId: string; label: string }[],
  accessToken: string,
): Promise<{ publicId: string; label: string }[]> => {
  const unique = [...new Map(accounts.map((a) => [a.publicId, a])).values()]
  const checks = await Promise.all(
    unique.map(async (a) => {
      try {
        const current = await getJson<Account>(`/companies/${companyPublicId}/accounts/${encodeURIComponent(a.publicId)}`, accessToken)
        return current.isActive && current.allowsPosting ? null : a
      } catch (err) {
        if (err instanceof ApiError && err.status === 404) return a
        throw err
      }
    }),
  )
  return checks.filter((a) => a !== null)
}

export const requestPeriodReopen = (companyPublicId: string, periodPublicId: string, reason: string, accessToken: string) =>
  postJson<PeriodReopenRequestResult>(`/companies/${companyPublicId}/accounting-periods/${periodPublicId}/reopen-requests`, { reason }, accessToken)

export const resolvePeriodReopen = (companyPublicId: string, requestPublicId: string, approve: boolean, notes: string | null, accessToken: string) =>
  postJson<PeriodReopenRequestResult>(`/companies/${companyPublicId}/period-reopen-requests/${requestPublicId}/resolution`, { approve, notes }, accessToken)
