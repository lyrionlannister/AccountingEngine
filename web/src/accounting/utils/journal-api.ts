import { postJson } from '../../lib/http'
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
