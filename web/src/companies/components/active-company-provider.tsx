import { useMemo } from 'react'
import type { ReactNode } from 'react'
import { useAuth } from '../../auth/hooks/use-auth'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import { DEFAULT_TERMINOLOGY, TERMINOLOGY_BY_COUNTRY } from '../constants/terminology'
import { ActiveCompanyContext } from '../hooks/use-active-company'
import type { Company } from '../types/company'

/** Lee el detalle de la empresa activa una vez y deriva la terminología de su país. */
export const ActiveCompanyProvider = ({ children }: { children: ReactNode }) => {
  const { activeCompany } = useAuth()
  const { data } = useApiQuery<Company>(activeCompany ? `/companies/${activeCompany.companyPublicId}` : null, { global: true })

  const value = useMemo(() => {
    const company = data && typeof data.countryCode === 'string' ? data : null
    return { company, terms: (company && TERMINOLOGY_BY_COUNTRY[company.countryCode]) || DEFAULT_TERMINOLOGY }
  }, [data])

  return <ActiveCompanyContext.Provider value={value}>{children}</ActiveCompanyContext.Provider>
}
