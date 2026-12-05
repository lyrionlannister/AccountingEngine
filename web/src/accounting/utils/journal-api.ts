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

export const closeAccountingPeriod = (companyPublicId: string, periodPublicId: string, accessToken: string) =>
  postJson(`/companies/${companyPublicId}/accounting-periods/${periodPublicId}/closure`, undefined, accessToken)
