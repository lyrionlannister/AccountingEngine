export type Reminder = {
  publicId: string
  title: string
  detail: string | null
  dueAtUtc: string
  timeZoneId: string
  recurrence: string
  status: string
  urgent: boolean
  source: string
  isMine: boolean
  assignedToMe: boolean
  isAssigned: boolean
  seriesId: string
  notifiedAt: string | null
  completedAt: string | null
}

export type UserNotification = {
  publicId: string
  kind: string
  title: string
  body: string | null
  link: string | null
  isRead: boolean
  createdAt: string
}

export type NotificationPreference = {
  timeZoneId: string
  quietFrom: string | null
  quietUntil: string | null
  remindersEnabled: boolean
  systemEnabled: boolean
}

export type CompanyMember = {
  membershipPublicId: string
  userPublicId: string
  email: string
  role: string
}
