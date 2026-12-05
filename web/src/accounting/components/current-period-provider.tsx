import { useCallback, useMemo, useState } from 'react'
import type { ReactNode } from 'react'
import { useAuth } from '../../auth/hooks/use-auth'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import type { PagedResult } from '../../lib/types/paged-result'
import { buildPath } from '../../lib/utils/build-path'
import { currentPeriodStorageKey } from '../constants/current-period-storage'
import { PERIODS_PAGE_SIZE } from '../constants/period-labels'
import { CurrentPeriodContext } from '../hooks/use-current-period'
import type { AccountingPeriod } from '../types/period'
import { defaultPeriod } from '../utils/default-period'

/** Período en curso compartido por el header, pólizas y balanza. Se monta una vez por empresa activa. */
export const CurrentPeriodProvider = ({ children }: { children: ReactNode }) => {
  const { data, error, loading, reload } = useApiQuery<PagedResult<AccountingPeriod>>(
    buildPath('/accounting-periods', { pageSize: PERIODS_PAGE_SIZE }),
  )
  const { activeCompany } = useAuth()
  const storageKey = activeCompany ? currentPeriodStorageKey(activeCompany.companyPublicId) : null
  const [selectedPublicId, setSelectedPublicId] = useState<string | null>(() =>
    storageKey ? sessionStorage.getItem(storageKey) : null,
  )

  const setCurrent = useCallback(
    (periodPublicId: string) => {
      setSelectedPublicId(periodPublicId)
      if (storageKey) sessionStorage.setItem(storageKey, periodPublicId)
    },
    [storageKey],
  )

  const value = useMemo(() => {
    const periods = Array.isArray(data?.items) ? data.items : []
    const current = periods.find((p) => p.publicId === selectedPublicId) ?? defaultPeriod(periods)
    return { periods, current, setCurrent, loading, error, reload }
  }, [data, selectedPublicId, setCurrent, loading, error, reload])

  return <CurrentPeriodContext.Provider value={value}>{children}</CurrentPeriodContext.Provider>
}
