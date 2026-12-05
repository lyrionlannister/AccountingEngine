import type { ApiError } from '../../lib/http'
import type { AccountingPeriod } from './period'

export type CurrentPeriodContextValue = {
  periods: AccountingPeriod[]
  current: AccountingPeriod | null
  setCurrent: (periodPublicId: string) => void
  loading: boolean
  error: ApiError | null
  reload: () => void
}
