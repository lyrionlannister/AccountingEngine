import { createContext, useContext } from 'react'
import { DEFAULT_TERMINOLOGY } from '../constants/terminology'
import type { ActiveCompanyContextValue } from '../types/active-company-context-value'

export const ActiveCompanyContext = createContext<ActiveCompanyContextValue>({ company: null, terms: DEFAULT_TERMINOLOGY })

export const useActiveCompany = (): ActiveCompanyContextValue => useContext(ActiveCompanyContext)
