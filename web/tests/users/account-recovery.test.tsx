import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { App } from '../../src/app'
import { AuthProvider } from '../../src/auth/components/auth-provider'
import { mockApi, postedBody } from '../helpers/render-app'

const renderAt = (path: string) =>
  render(
    <MemoryRouter initialEntries={[path]}>
      <AuthProvider>
        <App />
      </AuthProvider>
    </MemoryRouter>,
  )

describe('Recuperación de la cuenta', () => {
  beforeEach(() => sessionStorage.clear())
  afterEach(() => vi.unstubAllGlobals())

  it('verificar el correo pide un clic: abrir el enlace no lo gasta', async () => {
    const fetchMock = mockApi([{ match: (u) => u.endsWith('/verify-email'), body: { message: 'Correo verificado.' } }])
    renderAt('/verificar-correo?token=abc')
    const button = screen.getByRole('button', { name: 'Verificar mi correo' })
    expect(postedBody(fetchMock, '/verify-email')).toBeUndefined()
    fireEvent.click(button)
    await waitFor(() => expect(screen.getByRole('heading', { name: 'Iniciar sesión' })).toBeInTheDocument())
    expect(screen.getByText('Correo verificado.')).toBeInTheDocument()
    expect(postedBody(fetchMock, '/verify-email')).toEqual({ token: 'abc' })
  })

  it('con un enlace vencido ofrece pedir otro', async () => {
    const fetchMock = mockApi([
      { match: (u) => u.endsWith('/verify-email'), status: 400, body: { title: 'Enlace no válido', detail: 'El enlace venció.' } },
      { match: (u) => u.endsWith('/resend-verification'), status: 202, body: { message: 'Te escribimos.' } },
    ])
    renderAt('/verificar-correo?token=viejo')
    fireEvent.click(screen.getByRole('button', { name: 'Verificar mi correo' }))
    fireEvent.change(await screen.findByLabelText('Correo'), { target: { value: 'ana@acme.test' } })
    fireEvent.click(screen.getByRole('button', { name: 'Enviar enlace' }))
    expect(await screen.findByText('Te escribimos.')).toBeInTheDocument()
    expect(postedBody(fetchMock, '/resend-verification')).toEqual({ email: 'ana@acme.test' })
  })

  it('desde el login se llega a recuperar la contraseña y la respuesta es neutra', async () => {
    mockApi([{ match: (u) => u.endsWith('/forgot-password'), status: 202, body: { message: 'Si el correo tiene una cuenta, te escribimos.' } }])
    renderAt('/login')
    fireEvent.click(screen.getByRole('link', { name: 'Olvidé mi contraseña' }))
    fireEvent.change(screen.getByLabelText('Correo'), { target: { value: 'ana@acme.test' } })
    fireEvent.click(screen.getByRole('button', { name: 'Enviar enlace' }))
    expect(await screen.findByText('Si el correo tiene una cuenta, te escribimos.')).toBeInTheDocument()
  })

  it('restablecer exige 12 caracteres y que coincidan', async () => {
    const fetchMock = mockApi([{ match: (u) => u.endsWith('/reset-password'), body: { message: 'Contraseña restablecida.' } }])
    renderAt('/restablecer-contrasena?token=t1')
    const save = screen.getByRole('button', { name: 'Guardar contraseña' })
    const type = (label: string, value: string) => fireEvent.change(screen.getByLabelText(label), { target: { value } })

    type('Contraseña nueva', 'corta')
    type('Repite la contraseña', 'corta')
    expect(save).toBeDisabled()
    type('Contraseña nueva', 'una-clave-larga')
    type('Repite la contraseña', 'otra-clave-larga')
    expect(screen.getByText('Las contraseñas no coinciden.')).toBeInTheDocument()
    expect(save).toBeDisabled()
    type('Repite la contraseña', 'una-clave-larga')
    fireEvent.click(save)

    await waitFor(() => expect(screen.getByRole('heading', { name: 'Iniciar sesión' })).toBeInTheDocument())
    expect(postedBody(fetchMock, '/reset-password')).toEqual({ token: 't1', newPassword: 'una-clave-larga' })
  })

  it('sin token no deja escribir una contraseña que no se podría guardar', () => {
    mockApi([])
    renderAt('/restablecer-contrasena')
    expect(screen.getByRole('alert')).toHaveTextContent('El enlace está incompleto')
    expect(screen.queryByLabelText('Contraseña nueva')).not.toBeInTheDocument()
  })
})
