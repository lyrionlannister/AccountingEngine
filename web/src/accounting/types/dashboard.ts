/** Período abierto actual del panel; daysToClose negativo = ya venció y sigue abierto. */
export type DashboardPeriod = {
  publicId: string
  name: string
  startDate: string
  endDate: string
  daysToClose: number
}

/** Saldos héroe en moneda base: disponible y por cobrar deudores, por pagar positivo cuando se debe. */
export type DashboardBalances = {
  cashAndBanks: number
  accountsReceivable: number
  accountsPayable: number
  revenueThisMonth: number
  expensesThisMonth: number
  resultThisMonth: number
}

export type DashboardTaskSeverity = 'high' | 'medium' | 'low'

/** Tarea derivada de pendientes reales; link es la ruta interna donde se resuelve. */
export type DashboardTask = {
  kind: string
  title: string
  detail: string
  count: number
  severity: DashboardTaskSeverity
  link: string
}

export type DashboardReminder = {
  publicId: string
  title: string
  dueAtUtc: string
  urgent: boolean
}

export type DashboardNotice = {
  publicId: string
  kind: string
  title: string
  body: string | null
  link: string | null
  isRead: boolean
  createdAt: string
}

/** Ingresos contra gastos de un mes calendario; mes sin movimientos viene en ceros. */
export type DashboardMonthFlow = {
  year: number
  month: number
  revenue: number
  expenses: number
}

/** Respuesta de GET /dashboard/today: todo el panel del día en una sola llamada. */
export type DashboardToday = {
  date: string
  currencyCode: string
  currentPeriod: DashboardPeriod | null
  balances: DashboardBalances
  tasks: DashboardTask[]
  upcomingReminders: DashboardReminder[]
  notices: DashboardNotice[]
  unreadNotifications: number
  monthlyFlow: DashboardMonthFlow[]
}
