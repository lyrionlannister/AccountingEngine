import { postJson } from '../../lib/http'
import type { Account } from '../types/account'
import type { MasterDataRow, MasterDataTab } from '../types/master-data'
import type {
  CreateAccountBody,
  CreateAccountingPeriodBody,
  CreateMasterDataBody,
  CreateVoucherTypeBody,
} from '../types/master-data-request'
import type { AccountingPeriod } from '../types/period'

export const createMasterData = (
  companyPublicId: string,
  kind: MasterDataTab,
  body: CreateMasterDataBody | CreateVoucherTypeBody,
  accessToken: string,
) => postJson<MasterDataRow>(`/companies/${companyPublicId}/${kind}`, body, accessToken)

export const createAccount = (companyPublicId: string, body: CreateAccountBody, accessToken: string) =>
  postJson<Account>(`/companies/${companyPublicId}/accounts`, body, accessToken)

export const createAccountingPeriod = (companyPublicId: string, body: CreateAccountingPeriodBody, accessToken: string) =>
  postJson<AccountingPeriod>(`/companies/${companyPublicId}/accounting-periods`, body, accessToken)
