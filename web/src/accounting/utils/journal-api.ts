import { postJson } from '../../lib/http'
import type { JournalEntryWriteResult, PostJournalEntryBody, ReverseJournalEntryBody } from '../types/journal-entry-request'

export const postJournalEntry = (companyPublicId: string, body: PostJournalEntryBody, accessToken: string) =>
  postJson<JournalEntryWriteResult>(`/companies/${companyPublicId}/journal-entries`, body, accessToken)

export const reverseJournalEntry = (
  companyPublicId: string,
  entryPublicId: string,
  body: ReverseJournalEntryBody,
  accessToken: string,
) => postJson<JournalEntryWriteResult>(`/companies/${companyPublicId}/journal-entries/${entryPublicId}/reversal`, body, accessToken)

/**
 * La balanza sale de los snapshots de saldo (D-07) y el API no los recalcula al contabilizar: tras escribir, la
 * web recalcula las cuentas tocadas. Si alguna falla, la póliza ya quedó contabilizada; solo la balanza queda
 * desactualizada hasta el próximo recálculo.
 */
export const recalculateBalances = (companyPublicId: string, periodPublicId: string, accountPublicIds: string[], accessToken: string) =>
  Promise.allSettled(
    [...new Set(accountPublicIds)].map((accountPublicId) =>
      postJson(
        `/companies/${companyPublicId}/accounting-periods/${periodPublicId}/accounts/${accountPublicId}/balance-snapshot/recalculation`,
        undefined,
        accessToken,
      ),
    ),
  )

export const closeAccountingPeriod = (companyPublicId: string, periodPublicId: string, accessToken: string) =>
  postJson(`/companies/${companyPublicId}/accounting-periods/${periodPublicId}/closure`, undefined, accessToken)
