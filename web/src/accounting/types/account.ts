export type AccountNature = 'Debit' | 'Credit'

export type AccountType = 'Asset' | 'Liability' | 'Equity' | 'Revenue' | 'Expense'

export type Account = {
  publicId: string
  code: string
  name: string
  nature: AccountNature
  type: AccountType
  parentPublicId: string | null
  allowsPosting: boolean
  requiresCostCenter: boolean
  requiresParty: boolean
  isActive: boolean
}
