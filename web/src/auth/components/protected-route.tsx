import { Navigate, Outlet } from 'react-router'
import { useAuth } from '../hooks/use-auth'
import { SessionMonitor } from './session-monitor'

export const ProtectedRoute = () => {
  const { isAuthenticated } = useAuth()

  if (!isAuthenticated) return <Navigate to="/login" replace />

  return (
    <>
      <Outlet />
      <SessionMonitor />
    </>
  )
}
