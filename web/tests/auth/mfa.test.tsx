import { act, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { App } from '../../src/app'
import { AuthProvider } from '../../src/auth/components/auth-provider'
import { getJson } from '../../src/lib/http'
import { mockApi, postedBody, renderAppAt } from '../helpers/render-app'

const membership = { companyPublicId: 'c-acme', companyName: 'Acme', role: 0 }
const enrollment = { secret: 'JBSWY3DPEHPK3PXP', otpAuthUri: 'otpauth://totp/EsQuadra:ana?secret=JBSWY3DPEHPK3PXP' }

const enterPassword = () => {
  render(
    <MemoryRouter initialEntries={['/login']}>
      <AuthProvider>
        <App />
      </AuthProvider>
    </MemoryRouter>,
  )
  fireEvent.change(screen.getByLabelText('Correo'), { target: { value: 'ana@acme.test' } })
  fireEvent.change(screen.getByLabelText('Contraseña'), { target: { value: 's3cret' } })
  fireEvent.click(screen.getByRole('button', { name: 'Iniciar sesión' }))
}

describe('Ingreso con verificación en dos pasos', () => {
  beforeEach(() => sessionStorage.clear())
  afterEach(() => vi.unstubAllGlobals())

  it('pide el código y solo entonces abre la sesión', async () => {
    const fetchMock = mockApi([
      { match: (u) => u.endsWith('/auth/login'), body: { memberships: [], mfaChallenge: 'reto' } },
      { match: (u) => u.endsWith('/auth/mfa/verify'), body: { memberships: [membership] } },
    ])
    enterPassword()

    const code = await screen.findByLabelText('Código de verificación')
    expect(sessionStorage.getItem('ae_session')).toBeNull()
    fireEvent.change(code, { target: { value: ' 123456 ' } })
    fireEvent.click(screen.getByRole('button', { name: 'Verificar' }))

    await waitFor(() => expect(screen.getByRole('heading', { name: 'Panel financiero' })).toBeInTheDocument())
    expect(postedBody(fetchMock, '/auth/mfa/verify')).toEqual({ challenge: 'reto', code: '123456' })
    expect(JSON.parse(sessionStorage.getItem('ae_session')!).email).toBe('ana@acme.test')
  })

  it('un código equivocado muestra el error y deja reintentar o volver', async () => {
    mockApi([
      { match: (u) => u.endsWith('/auth/login'), body: { memberships: [], mfaChallenge: 'reto' } },
      { match: (u) => u.endsWith('/auth/mfa/verify'), status: 401, body: { title: 'Código no válido' } },
    ])
    enterPassword()
    fireEvent.change(await screen.findByLabelText('Código de verificación'), { target: { value: '000000' } })
    fireEvent.click(screen.getByRole('button', { name: 'Verificar' }))

    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Código no válido'))
    fireEvent.click(screen.getByRole('button', { name: 'Volver a la contraseña' }))
    expect(screen.getByRole('heading', { name: 'Iniciar sesión' })).toBeInTheDocument()
    expect(screen.getByLabelText('Contraseña')).toHaveValue('')
  })

  it('una cuenta obligada la activa y ve sus códigos de recuperación antes de entrar', async () => {
    const fetchMock = mockApi([
      { match: (u) => u.endsWith('/auth/login'), body: { memberships: [], mfaChallenge: 'reto', mfaEnrollmentRequired: true } },
      { match: (u) => u.endsWith('/auth/mfa/enroll/start'), body: enrollment },
      { match: (u) => u.endsWith('/auth/mfa/enroll/confirm'), body: { memberships: [membership], recoveryCodes: ['AAAA-1111', 'BBBB-2222'] } },
    ])
    enterPassword()

    fireEvent.click(await screen.findByRole('button', { name: 'Configurar verificación' }))
    expect(await screen.findByRole('img', { name: /Código QR/ })).toBeInTheDocument()
    expect(screen.getByText(enrollment.secret)).toBeInTheDocument()
    fireEvent.change(screen.getByLabelText('Código de verificación'), { target: { value: '123456' } })
    fireEvent.click(screen.getByRole('button', { name: 'Activar' }))

    expect(await screen.findByText('AAAA-1111')).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'Panel financiero' })).not.toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Ya los guardé' }))
    await waitFor(() => expect(screen.getByRole('heading', { name: 'Panel financiero' })).toBeInTheDocument())
    expect(postedBody(fetchMock, '/auth/mfa/enroll/confirm')).toEqual({ challenge: 'reto', code: '123456' })
  })

  it('con la sesión vencida pide el código encima de la pantalla, sin desmontarla', async () => {
    let expired = false
    vi.stubGlobal(
      'fetch',
      vi.fn().mockImplementation(async (url: string) => {
        const json = (status: number, body: unknown) => new Response(JSON.stringify(body), { status })
        if (url.endsWith('/auth/login')) return json(200, { memberships: [], mfaChallenge: 'reto' })
        if (url.endsWith('/auth/mfa/verify')) {
          expired = false
          return json(200, { memberships: [membership] })
        }
        return expired ? json(401, { title: 'No autorizado' }) : json(404, { title: 'No encontrado' })
      }),
    )
    renderAppAt('/cuenta')
    expect(screen.getByRole('heading', { name: 'Mi cuenta' })).toBeInTheDocument()
    expired = true
    await act(async () => {
      await getJson('/companies').catch(() => undefined)
    })

    fireEvent.change(await screen.findByLabelText('Correo'), { target: { value: 'ana@acme.test' } })
    fireEvent.change(screen.getByLabelText('Contraseña'), { target: { value: 's3cret' } })
    fireEvent.click(screen.getByRole('button', { name: 'Volver a entrar' }))
    fireEvent.change(await screen.findByLabelText('Código de verificación'), { target: { value: '123456' } })
    expect(screen.getByRole('heading', { name: 'Mi cuenta' })).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Verificar' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
  })
})

describe('Mi cuenta', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    sessionStorage.clear()
  })

  const me = (mfaEnabled: boolean) => ({ userId: 1, email: 'ana@acme.test', memberships: [membership], expiresAt: '2100-01-01T00:00:00Z', mfaEnabled })

  it('activa la verificación y muestra los códigos una vez', async () => {
    mockApi([
      { match: (u) => u.endsWith('/auth/me'), body: me(false) },
      { match: (u) => u.endsWith('/start-authenticated'), body: enrollment },
      { match: (u) => u.endsWith('/confirm-authenticated'), body: ['AAAA-1111'] },
    ])
    renderAppAt('/cuenta')
    fireEvent.click(await screen.findByRole('button', { name: 'Activar' }))
    fireEvent.click(screen.getByRole('button', { name: 'Configurar verificación' }))
    fireEvent.change(await screen.findByLabelText('Código de verificación'), { target: { value: '123456' } })
    fireEvent.click(screen.getByRole('button', { name: 'Activar' }))
    expect(await screen.findByText('AAAA-1111')).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Ya los guardé' }))
    expect(await screen.findByText('Verificación en dos pasos activada.')).toBeInTheDocument()
    expect(screen.queryByText('AAAA-1111')).not.toBeInTheDocument()
  })

  it('para desactivarla exige un código', async () => {
    const fetchMock = mockApi([
      { match: (u) => u.endsWith('/auth/me'), body: me(true) },
      { match: (u) => u.endsWith('/auth/mfa/disable'), body: null },
    ])
    renderAppAt('/cuenta')
    fireEvent.click(await screen.findByRole('button', { name: 'Desactivar' }))
    const dialog = await screen.findByRole('dialog')
    const submit = [...dialog.querySelectorAll('button')].find((b) => b.textContent === 'Desactivar')!
    expect(submit).toBeDisabled()
    fireEvent.change(screen.getByLabelText('Código de verificación'), { target: { value: '654321' } })
    fireEvent.click(submit)
    expect(await screen.findByText('Verificación en dos pasos desactivada.')).toBeInTheDocument()
    expect(postedBody(fetchMock, '/auth/mfa/disable')).toEqual({ code: '654321' })
  })
})
