import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import themeScript from '../../public/theme.js?raw'
import { mockApi, renderAppAt } from '../helpers/render-app'

const root = document.documentElement
const reloadPage = () => {
  delete root.dataset.theme
  new Function(themeScript)()
}
const openMenu = async () => userEvent.click(await screen.findByRole('button', { name: 'Menú de usuario' }))
const option = (name: string) => screen.getByRole('menuitemradio', { name })

describe('Selector de tema', () => {
  afterEach(() => {
    vi.restoreAllMocks()
    vi.unstubAllGlobals()
    localStorage.clear()
    sessionStorage.clear()
    delete root.dataset.theme
  })

  it('sin elegir nada sigue el tema del sistema', async () => {
    mockApi([])
    reloadPage()
    renderAppAt('/cuenta')
    await openMenu()
    expect(option('Tema del sistema')).toBeChecked()
    expect(root.dataset.theme).toBeUndefined()
  })

  it('aplica el tema elegido, lo marca y lo conserva al recargar', async () => {
    mockApi([])
    renderAppAt('/cuenta')
    await openMenu()
    await userEvent.click(option('Tema oscuro'))
    expect(root.dataset.theme).toBe('dark')

    reloadPage()
    expect(root.dataset.theme).toBe('dark')
    await openMenu()
    expect(option('Tema oscuro')).toBeChecked()
    expect(option('Tema claro')).not.toBeChecked()
  })

  it('volver al del sistema quita la preferencia guardada', async () => {
    mockApi([])
    localStorage.setItem('theme', 'light')
    reloadPage()
    renderAppAt('/cuenta')
    await openMenu()
    expect(option('Tema claro')).toBeChecked()
    await userEvent.click(option('Tema del sistema'))
    reloadPage()
    expect(root.dataset.theme).toBeUndefined()
  })

  it('un valor guardado desconocido se ignora', () => {
    localStorage.setItem('theme', 'rosa')
    reloadPage()
    expect(root.dataset.theme).toBeUndefined()
  })

  it('si el navegador no deja guardar, el tema igual cambia', async () => {
    mockApi([])
    renderAppAt('/cuenta')
    await openMenu()
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new DOMException('bloqueado', 'SecurityError')
    })
    await userEvent.click(option('Tema oscuro'))
    expect(root.dataset.theme).toBe('dark')
  })
})
