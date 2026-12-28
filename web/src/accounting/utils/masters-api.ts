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
) => postJson<MasterDataRow>(`/companies/${companyPublicId}/${kind}`, body)

export const createAccount = (companyPublicId: string, body: CreateAccountBody) =>
  postJson<Account>(`/companies/${companyPublicId}/accounts`, body)

export const createAccountingPeriod = (companyPublicId: string, body: CreateAccountingPeriodBody) =>
  postJson<AccountingPeriod>(`/companies/${companyPublicId}/accounting-periods`, body)
