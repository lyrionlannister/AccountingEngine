import { Navigate, Outlet } from 'react-router'
import { useAuth } from '../../auth/hooks/use-auth'

/** Ninguna pantalla de la app se muestra sin una empresa activa: sin ella, el usuario va al selector. */
export const ActiveCompanyRoute = () => {
  const { activeCompany } = useAuth()

  if (!activeCompany) return <Navigate to="/seleccionar-empresa" replace />

  return <Outlet />
}
