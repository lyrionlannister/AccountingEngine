import { useMemo, useState } from 'react'
import type { ReactNode } from 'react'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import type { PagedResult } from '../../lib/types/paged-result'
import { buildPath } from '../../lib/utils/build-path'
import { PERIODS_PAGE_SIZE } from '../constants/period-labels'
import { CurrentPeriodContext } from '../hooks/use-current-period'
import type { AccountingPeriod } from '../types/period'
import { defaultPeriod } from '../utils/default-period'

/** Período en curso compartido por el header, pólizas y balanza. Se monta una vez por empresa activa. */
export const CurrentPeriodProvider = ({ children }: { children: ReactNode }) => {
  const { data, error, loading, reload } = useApiQuery<PagedResult<AccountingPeriod>>(
    buildPath('/accounting-periods', { pageSize: PERIODS_PAGE_SIZE }),
  )
  const [selectedPublicId, setSelectedPublicId] = useState<string | null>(null)

  const value = useMemo(() => {
    const periods = Array.isArray(data?.items) ? data.items : []
    const current = periods.find((p) => p.publicId === selectedPublicId) ?? defaultPeriod(periods)
    return { periods, current, setCurrent: setSelectedPublicId, loading, error, reload }
  }, [data, selectedPublicId, loading, error, reload])

  return <CurrentPeriodContext.Provider value={value}>{children}</CurrentPeriodContext.Provider>
}
