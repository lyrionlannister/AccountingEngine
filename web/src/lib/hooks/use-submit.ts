import { useCallback, useState } from 'react'
import { ApiError, NETWORK_ERROR_MESSAGE, firstFieldError } from '../http'

/**
 * Estado de un formulario que envía al API: evita el doble envío, limpia el error anterior al reintentar y separa el
 * mensaje general de los errores por campo que devuelve el API (ProblemDetails.errors).
 */
export const useSubmit = () => {
  const [submitting, setSubmitting] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [fieldErrors, setFieldErrors] = useState<Record<string, string[]>>({})

  const run = useCallback(async <T,>(action: () => Promise<T>): Promise<T | undefined> => {
    setSubmitting(true)
    setError(null)
    setFieldErrors({})
    try {
      return await action()
    } catch (err) {
      const apiError = err instanceof ApiError ? err : new ApiError(0, NETWORK_ERROR_MESSAGE)
      setError(apiError.message)
      setFieldErrors(apiError.fieldErrors)
      return undefined
    } finally {
      setSubmitting(false)
    }
  }, [])

  const fieldError = useCallback((field: string) => firstFieldError(fieldErrors, field), [fieldErrors])

  return { submitting, error, setError, fieldError, run }
}
