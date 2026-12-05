import { createContext, useContext } from 'react'
import type { CurrentPeriodContextValue } from '../types/current-period-context-value'

export const CurrentPeriodContext = createContext<CurrentPeriodContextValue | undefined>(undefined)

export const useCurrentPeriod = (): CurrentPeriodContextValue => {
  const context = useContext(CurrentPeriodContext)
  if (!context) throw new Error('useCurrentPeriod debe usarse dentro de un CurrentPeriodProvider')
  return context
}
