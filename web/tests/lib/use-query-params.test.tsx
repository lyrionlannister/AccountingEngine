import { act, renderHook } from '@testing-library/react'
import type { ReactNode } from 'react'
import { MemoryRouter, useLocation } from 'react-router'
import { describe, expect, it } from 'vitest'
import { useQueryParams } from '../../src/lib/hooks/use-query-params'

const wrapper = ({ children }: { children: ReactNode }) => <MemoryRouter initialEntries={['/polizas?period=p1&account=a1&page=3']}>{children}</MemoryRouter>

const useParamsAndLocation = () => ({ params: useQueryParams(), location: useLocation() })

describe('useQueryParams', () => {
  it('dos cambios seguidos parten del último escrito: limpiar y luego filtrar no restaura lo limpiado', () => {
    const { result } = renderHook(useParamsAndLocation, { wrapper })

    act(() => {
      result.current.params.clearFilters(['period'])
      result.current.params.setFilter('from', '2026-12-11')
    })

    expect(result.current.location.search).toBe('?period=p1&from=2026-12-11')
  })

  it('cambiar un filtro vuelve a la página 1', () => {
    const { result } = renderHook(useParamsAndLocation, { wrapper })

    act(() => result.current.params.setFilter('status', 'Posted'))

    expect(result.current.location.search).toBe('?period=p1&account=a1&status=Posted')
    expect(result.current.params.page).toBe(1)
  })
})
