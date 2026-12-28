export type SystemAuditEntry = {
  publicId: string
  type: string
  occurredAt: string
  actorUserId: number | null
  actorEmail: string | null
  subjectUserId: number | null
  subjectEmail: string | null
  companyPublicId: string | null
  companyName: string | null
  ip: string | null
  detail: Record<string, string> | null
}
