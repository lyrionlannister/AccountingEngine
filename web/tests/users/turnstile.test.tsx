import { act, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { App } from '../../src/app'
import { AuthProvider } from '../../src/auth/components/auth-provider'
import { mockApi, postedBody } from '../helpers/render-app'

describe('Verificación anti-abuso del registro', () => {
  const callbacks: ((token: string) => void)[] = []
  const remove = vi.fn()

  beforeEach(() => {
    sessionStorage.clear()
    callbacks.length = 0
    vi.stubEnv('VITE_TURNSTILE_SITE_KEY', 'sitio')
    vi.stubGlobal('turnstile', {
      render: (_: HTMLElement, options: { callback: (token: string) => void }) => {
        callbacks.push(options.callback)
        return `w${callbacks.length}`
      },
      remove,
    })
  })

  afterEach(() => {
    vi.unstubAllGlobals()
    vi.unstubAllEnvs()
  })

  it('no deja enviar sin verificar, manda el token y tras un error pide otra verificación', async () => {
    const fetchMock = mockApi([{ match: (u) => u.endsWith('/users/register'), status: 400, body: { title: 'Verificación anti-abuso fallida' } }])
    render(
      <MemoryRouter initialEntries={['/registro']}>
        <AuthProvider>
          <App />
        </AuthProvider>
      </MemoryRouter>,
    )
    for (const [label, value] of [['Correo', 'ana@acme.test'], ['Contraseña', 'una-clave-larga'], ['Nombre del grupo empresarial', 'Acme'], ['Nombre de la empresa', 'Acme CO']])
      fireEvent.change(screen.getByLabelText(label), { target: { value } })
    const submit = screen.getByRole('button', { name: 'Crear cuenta' })
    await waitFor(() => expect(callbacks).toHaveLength(1))
    expect(submit).toBeDisabled()

    act(() => callbacks[0]('token-1'))
    expect(submit).toBeEnabled()
    fireEvent.click(submit)

    await waitFor(() => expect(screen.getByRole('alert')).toBeInTheDocument())
    expect(postedBody(fetchMock, '/users/register')).toMatchObject({ captchaToken: 'token-1' })
    await waitFor(() => expect(callbacks).toHaveLength(2))
    expect(remove).toHaveBeenCalledWith('w1')
    expect(submit).toBeDisabled()
  })
})
