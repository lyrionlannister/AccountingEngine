import { postJson, putJson } from '../../lib/http'
import type { Account } from '../types/account'
import type { MasterDataRow, MasterDataTab } from '../types/master-data'
import type {
  CreateAccountBody,
  CreateAccountingPeriodBody,
  CreateMasterDataBody,
  CreateVoucherTypeBody,
  UpdateAccountBody,
  UpdateMasterDataBody,
  UpdateVoucherTypeBody,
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

/** Edita un maestro simple o tipo de comprobante. El código no se edita. Solo Admin. */
export const updateMasterData = (
  companyPublicId: string,
  kind: MasterDataTab,
  publicId: string,
  body: UpdateMasterDataBody | UpdateVoucherTypeBody,
) => putJson<MasterDataRow>(`/companies/${companyPublicId}/${kind}/${publicId}`, body)

/** Desactiva un maestro: deja de admitir movimientos nuevos; el API rechaza si rompe referencias vivas. */
export const deactivateMasterData = (companyPublicId: string, kind: MasterDataTab, publicId: string) =>
  postJson<MasterDataRow>(`/companies/${companyPublicId}/${kind}/${publicId}/deactivation`)

export const activateMasterData = (companyPublicId: string, kind: MasterDataTab, publicId: string) =>
  postJson<MasterDataRow>(`/companies/${companyPublicId}/${kind}/${publicId}/activation`)

/** Edita una cuenta del PUC. El código no se edita; con movimientos solo cambian nombre y exigencias. */
export const updateAccount = (companyPublicId: string, publicId: string, body: UpdateAccountBody) =>
  putJson<Account>(`/companies/${companyPublicId}/accounts/${publicId}`, body)

export const deactivateAccount = (companyPublicId: string, publicId: string) =>
  postJson<Account>(`/companies/${companyPublicId}/accounts/${publicId}/deactivation`)

export const activateAccount = (companyPublicId: string, publicId: string) =>
  postJson<Account>(`/companies/${companyPublicId}/accounts/${publicId}/activation`)
