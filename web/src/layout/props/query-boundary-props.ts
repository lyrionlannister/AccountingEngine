import type { ReactNode } from 'react'
import type { ApiError } from '../../lib/http'

export type QueryBoundaryProps = {
  loading: boolean
  error: ApiError | null
  onRetry?: () => void
  children: ReactNode
}
