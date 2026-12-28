import type { CompanyMember } from '../types/company-member'

export type AddMemberDialogProps = {
  onClose: () => void
  onAdded: (member: CompanyMember) => void
}

export type EditMemberDialogProps = {
  member: CompanyMember
  onClose: () => void
  /** El cambio se guardó; `message` lo describe. */
  onSaved: (message: string) => void
}
