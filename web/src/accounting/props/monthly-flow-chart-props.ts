import type { DashboardMonthFlow } from '../types/dashboard'

export type MonthlyFlowChartProps = {
  months: DashboardMonthFlow[]
  currencyCode: string
  countryCode?: string | null
}
