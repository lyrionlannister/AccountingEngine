import type { AccountNature, AccountType } from './account'

export type CreateMasterDataBody = { code: string; name: string }

export type CreateVoucherTypeBody = CreateMasterDataBody & { numberingMode: 'Automatic' | 'Manual' }

export type CreateAccountBody = {
  code: string
  name: string
  nature: AccountNature
  type: AccountType
  parentPublicId: string | null
  allowsPosting: boolean
  requiresCostCenter: boolean
  requiresParty: boolean
}

export type UpdateMasterDataBody = { name: string }

export type UpdateVoucherTypeBody = UpdateMasterDataBody & { numberingMode: 'Automatic' | 'Manual' }

export type UpdateAccountBody = Omit<CreateAccountBody, 'code'>

export type CreateAccountingPeriodBody = { name: string; startDate: string; endDate: string }
