// Guion de aceptación del plan de cierre web (Fase 7), contra el API real y en el navegador.
//
// Requisitos: web (Vite) y API levantados, `psql` con acceso a la base, Redis, Playwright instalado.
// Variables:
//   BASE_URL            web, p. ej. http://127.0.0.1:5173
//   PG_URL              conexión de psql con permisos de escritura (agrega la membresía del 2.º admin
//                       y borra las sesiones para forzar el vencimiento)
//   REDIS_CLI           comando de redis-cli con su contraseña, p. ej. "redis-cli -a change-me --no-auth-warning"
//   SECOND_EMAIL/SECOND_PASSWORD  un usuario existente que aprobará la reapertura como 2.º admin
//   SHOTS_DIR           carpeta para las capturas (se crea)
// Cada corrida registra una empresa nueva. El API limita el registro a 5 por hora y el inicio de sesión
// a 10 cada 15 minutos por IP: entre corridas seguidas hay que esperar o reiniciar el API.
//
// Uso: node scripts/aceptacion-cierre.cjs
const { chromium } = require('playwright')
const fs = require('fs')
const { execSync } = require('child_process')
const SHOTS = process.env.SHOTS_DIR || 'aceptacion-capturas'
fs.mkdirSync(SHOTS, { recursive: true })
const S = `${SHOTS}/paso-`
const BASE = process.env.BASE_URL || 'http://127.0.0.1:5173'
const sql = (q) => execSync(`psql "${process.env.PG_URL || 'postgresql://postgres@127.0.0.1/accounting_engine'}" -Atc "${q}"`).toString().trim()
const stamp = Date.now().toString().slice(-6)
const EMAIL = `aceptacion${stamp}@esquadra.local`
const PASS = 'Aceptacion#2026'
const SECOND_EMAIL = process.env.SECOND_EMAIL || 'contadora@esquadra.local'
const SECOND_PASSWORD = process.env.SECOND_PASSWORD || ''
const COMPANY = `Aceptación ${stamp} SA de CV`
const results = []
let n = 0

async function step(page, name, fn) {
  n += 1
  const id = String(n).padStart(2, '0')
  try {
    const note = await fn()
    results.push({ id, name, ok: true, note: note || '' })
    console.log(`PASS ${id} ${name}${note ? ' — ' + note : ''}`)
  } catch (e) {
    results.push({ id, name, ok: false, note: String(e.message || e).split('\n')[0] })
    console.log(`FAIL ${id} ${name} — ${String(e.message || e).split('\n').slice(0, 3).join(' | ')}`)
  }
  await page.screenshot({ path: `${S}${id}.png`, fullPage: true }).catch(() => {})
}
const assert = (c, m) => { if (!c) throw new Error(m) }

async function pick(page, comboName, text, optionName) {
  const c = page.getByRole('combobox', { name: comboName })
  await c.click()
  await c.fill(text)
  await page.getByRole('option', { name: optionName }).first().click()
}
async function selectByText(root, label, text) {
  const sel = root.getByLabel(label, { exact: true })
  const opts = await sel.locator('option').evaluateAll((os) => os.map((o) => ({ v: o.value, t: o.textContent })))
  const hit = opts.find((o) => o.t.includes(text))
  if (!hit) throw new Error(`"${label}" no tiene opción con "${text}": ${opts.map((o) => o.t).join(', ')}`)
  await sel.selectOption(hit.v)
}
async function login(page, email, pass, companyText) {
  await page.goto(BASE + '/login')
  await page.getByLabel('Correo').fill(email)
  await page.getByLabel('Contraseña').fill(pass)
  await page.getByRole('button', { name: /iniciar|entrar/i }).click()
  await page.waitForURL(/panel|seleccionar-empresa/, { timeout: 10000 })
  if (page.url().includes('seleccionar-empresa')) {
    await page.getByText(companyText).click()
    await page.waitForURL(/panel/, { timeout: 10000 })
  }
}
const dialog = (page) => page.getByRole('dialog').last()

;(async () => {
  const browser = await chromium.launch()
  const ctx = await browser.newContext({ viewport: { width: 1360, height: 900 } })
  const page = await ctx.newPage()
  const errors = []
  page.on('console', (m) => { if (m.type() === 'error') errors.push(m.text()) })
  const posts = []
  page.on('request', (r) => { if (r.method() !== 'GET') posts.push(`${r.method()} ${r.url()}`) })

  await step(page, 'Registro de empresa nueva', async () => {
    await page.goto(BASE + '/registro')
    await page.getByLabel('Correo').fill(EMAIL)
    await page.getByLabel('Contraseña').fill(PASS)
    await page.getByLabel('Nombre del grupo empresarial').fill(`Grupo ${stamp}`)
    await page.getByLabel('Nombre de la empresa').fill(COMPANY)
    await page.getByRole('button', { name: 'Crear cuenta' }).click()
    await page.waitForURL(/login/, { timeout: 10000 })
    await login(page, EMAIL, PASS, COMPANY)
    return EMAIL
  })

  await step(page, 'Panel sin período lleva a Períodos', async () => {
    await page.waitForTimeout(800)
    const link = page.getByRole('link', { name: 'Ir a períodos' })
    assert(await link.count(), 'no aparece el enlace "Ir a períodos"')
    await link.click()
    await page.waitForURL(/periodos/)
  })

  await step(page, 'Alta de período desde la pantalla', async () => {
    await page.getByRole('button', { name: 'Nuevo período' }).click()
    const d = dialog(page)
    await d.getByLabel('Nombre').fill('Diciembre 2026')
    await d.getByLabel('Inicio').fill('2026-12-01')
    await d.getByLabel('Fin').fill('2026-12-31')
    await d.getByRole('button', { name: 'Crear período' }).click()
    await d.waitFor({ state: 'detached', timeout: 8000 })
    await page.getByRole('cell', { name: 'Diciembre 2026' }).first().waitFor({ timeout: 5000 })
  })

  await step(page, 'Período encimado se rechaza en pantalla', async () => {
    await page.getByRole('button', { name: 'Nuevo período' }).click()
    const d = dialog(page)
    await d.getByLabel('Nombre').fill('Encimado')
    await d.getByLabel('Inicio').fill('2026-12-15')
    await d.getByLabel('Fin').fill('2027-01-14')
    await page.waitForTimeout(200)
    const disabled = await d.getByRole('button', { name: 'Crear período' }).isDisabled()
    const text = await d.textContent()
    await d.getByRole('button', { name: 'Cancelar' }).click()
    assert(disabled, 'el botón Crear período sigue activo con fechas encimadas')
    return text.match(/[^.]*encim[^.]*\./i)?.[0] || ''
  })

  const accounts = [
    { code: '1000', name: 'Activo circulante', type: 'Activo', posting: false },
    { code: '1101', name: 'Caja', type: 'Activo', parent: '1000' },
    { code: '1102', name: 'Bancos', type: 'Activo', parent: '1000' },
    { code: '3101', name: 'Capital social', type: 'Capital' },
    { code: '3201', name: 'Utilidad acumulada', type: 'Capital' },
    { code: '4101', name: 'Ventas', type: 'Ingresos', cc: true },
    { code: '5101', name: 'Gastos generales', type: 'Gastos' },
  ]
  await step(page, 'Alta de 7 cuentas (agrupación, hijas, exige centro de costo)', async () => {
    await page.goto(BASE + '/cuentas')
    for (const a of accounts) {
      await page.getByRole('button', { name: 'Nueva cuenta' }).click()
      const d = dialog(page)
      await d.getByLabel('Código').fill(a.code)
      await d.getByLabel('Nombre').fill(a.name)
      await selectByText(d, 'Tipo', a.type)
      if (a.parent) await pick(page, 'Cuenta de agrupación', a.parent, new RegExp(`^${a.parent} · `))
      if (a.posting === false) await d.getByText('Admite movimientos').click()
      if (a.cc) await d.getByText('Exige centro de costo').click()
      await d.getByRole('button', { name: 'Guardar cuenta' }).click()
      await d.waitFor({ state: 'detached', timeout: 8000 })
    }
    await page.waitForTimeout(500)
    const rows = await page.getByRole('row').count()
    assert(rows >= 8, `solo hay ${rows - 1} filas en el catálogo`)
    return `${rows - 1} filas`
  })

  await step(page, 'Código de cuenta repetido muestra el error del API', async () => {
    await page.getByRole('button', { name: 'Nueva cuenta' }).click()
    const d = dialog(page)
    await d.getByLabel('Código').fill('1101')
    await d.getByLabel('Nombre').fill('Caja repetida')
    await d.getByRole('button', { name: 'Guardar cuenta' }).click()
    await page.waitForTimeout(1200)
    const txt = await d.textContent()
    await d.getByRole('button', { name: 'Cancelar' }).click()
    assert(/exist|repet|ya /i.test(txt), 'no se ve el error de código repetido')
    return txt.match(/[^.]*(exist|repet|ya )[^.]*\./i)?.[0] || ''
  })

  await step(page, 'Búsqueda en cuentas', async () => {
    await page.getByLabel('Buscar').fill('banc')
    await page.waitForTimeout(400)
    const rows = await page.getByRole('row').allTextContents()
    assert(rows.length === 2 && rows[1].includes('Bancos'), `filas: ${rows.join(' / ')}`)
    await page.getByRole('button', { name: 'Limpiar filtros' }).click()
  })

  await step(page, 'Alta de maestros: centro de costo, tercero, DIA automático, ING manual', async () => {
    await page.goto(BASE + '/maestros')
    const add = async (tab, button, code, name, numbering) => {
      await page.getByRole('tab', { name: tab }).click()
      await page.getByRole('button', { name: button }).click()
      const d = dialog(page)
      await d.getByLabel('Código').fill(code)
      await d.getByLabel('Nombre').fill(name)
      if (numbering) await d.getByLabel('Numeración').selectOption(numbering)
      await d.getByRole('button', { name: 'Guardar' }).click()
      await d.waitFor({ state: 'detached', timeout: 8000 })
      await page.getByRole('cell', { name: code, exact: true }).waitFor({ timeout: 5000 })
    }
    await add('Centros de costo', 'Nuevo centro de costo', 'CC01', 'Mostrador')
    await add('Terceros', 'Nuevo tercero', 'CLI01', 'Cliente de mostrador')
    await add('Tipos de comprobante', 'Nuevo tipo de comprobante', 'DIA', 'Diario', 'Automatic')
    await add('Tipos de comprobante', 'Nuevo tipo de comprobante', 'ING', 'Ingresos', 'Manual')
  })

  await step(page, 'Apertura: Caja 50,000.00 y Bancos 150,000.00 contra Capital', async () => {
    await page.goto(BASE + '/apertura')
    await page.waitForTimeout(1200)
    const addLine = page.getByRole('button', { name: /agregar línea/i })
    while ((await page.getByRole('combobox', { name: /Cuenta de la línea/ }).count()) < 3) await addLine.click()
    await pick(page, 'Cuenta de la línea 1', '1101', /^1101 · /)
    await page.getByLabel('Debe de la línea 1').fill('50,000.00')
    await pick(page, 'Cuenta de la línea 2', '1102', /^1102 · /)
    await page.getByLabel('Debe de la línea 2').fill('150000')
    await pick(page, 'Cuenta de la línea 3', '3101', /^3101 · /)
    await page.getByLabel('Haber de la línea 3').fill('200,000')
    await page.getByRole('button', { name: 'Guardar apertura' }).click()
    await page.waitForTimeout(2000)
    const txt = await page.locator('body').textContent()
    assert(!/error|no se pudo/i.test(await page.getByRole('alert').allTextContents().then((a) => a.join(' '))), 'la apertura muestra un error: ' + (await page.getByRole('alert').allTextContents()).join(' '))
    return txt.match(/[^.]*(guard|registr)[^.]*\./i)?.[0] || ''
  })

  let entryUrl = ''
  await step(page, 'Póliza: "100,50" se rechaza con explicación', async () => {
    await page.goto(BASE + '/polizas/nueva')
    await page.waitForTimeout(1200)
    await selectByText(page, 'Tipo de comprobante', 'DIA')
    await page.getByLabel('Fecha').fill('2026-12-10')
    await page.getByLabel('Descripción', { exact: true }).fill('Venta de mostrador')
    await pick(page, 'Cuenta de la línea 1', 'caja', /^1101 · /)
    await page.getByLabel('Debe de la línea 1').fill('100,50')
    await pick(page, 'Cuenta de la línea 2', 'ventas', /^4101 · /)
    await page.getByLabel('Haber de la línea 2').fill('100.50')
    await page.waitForTimeout(300)
    const msg = (await page.locator('p.text-error-text').allTextContents()).join(' ')
    assert(/punto para los decimales/.test(msg), 'no aparece la explicación de la coma: ' + msg)
    assert(await page.getByRole('button', { name: 'Contabilizar' }).isDisabled(), 'Contabilizar sigue activo')
    return msg
  })

  await step(page, 'Póliza: cuenta que exige centro de costo y se contabiliza 100.50', async () => {
    await page.getByLabel('Debe de la línea 1').fill('100.50')
    await pick(page, 'Centro de costo de la línea 2', 'CC01', /^CC01 · /)
    await page.getByRole('button', { name: 'Contabilizar' }).click()
    await page.waitForURL(/\/polizas\/[0-9a-f-]{36}$/, { timeout: 10000 })
    await page.waitForTimeout(800)
    entryUrl = page.url()
    const d = await page.getByTestId('total-debit').textContent()
    assert(/100\.50/.test(d), 'total debe: ' + d)
    const pid = entryUrl.split('/').pop()
    const stored = sql(`select string_agg(monto_debito::text||'/'||monto_credito::text, ',') from lineas_asiento l join asientos_contables p on p.id=l.asiento_contable_id where p.id_publico='${pid}'`)
    assert(!/10050/.test(stored), 'se guardó 10050: ' + stored)
    return `en base: ${stored}`
  })

  await step(page, 'Póliza ING con folio manual 15', async () => {
    await page.goto(BASE + '/polizas/nueva')
    await page.waitForTimeout(1200)
    await selectByText(page, 'Tipo de comprobante', 'ING')
    await page.getByLabel('Folio').fill('15')
    await page.getByLabel('Fecha').fill('2026-12-11')
    await page.getByLabel('Descripción', { exact: true }).fill('Cobranza depositada')
    await pick(page, 'Cuenta de la línea 1', 'bancos', /^1102 · /)
    await page.getByLabel('Debe de la línea 1').fill('1,250.00')
    await pick(page, 'Cuenta de la línea 2', 'ventas', /^4101 · /)
    await pick(page, 'Centro de costo de la línea 2', 'mostrador', /^CC01 · /)
    await page.getByLabel('Haber de la línea 2').fill('1250')
    await page.getByRole('button', { name: 'Contabilizar' }).click()
    await page.waitForURL(/\/polizas\/[0-9a-f-]{36}$/, { timeout: 10000 })
    await page.waitForTimeout(800)
    const h = await page.getByRole('heading', { level: 1 }).textContent()
    assert(/ING 15$/.test(h.trim()), 'título: ' + h)
    return h
  })

  await step(page, 'Póliza de gasto con DIA', async () => {
    await page.goto(BASE + '/polizas/nueva')
    await page.waitForTimeout(1200)
    await selectByText(page, 'Tipo de comprobante', 'DIA')
    await page.getByLabel('Fecha').fill('2026-12-11')
    await page.getByLabel('Descripción', { exact: true }).fill('Papelería')
    await pick(page, 'Cuenta de la línea 1', 'gastos', /^5101 · /)
    await page.getByLabel('Debe de la línea 1').fill('350.25')
    await pick(page, 'Cuenta de la línea 2', 'caja', /^1101 · /)
    await page.getByLabel('Haber de la línea 2').fill('350.25')
    await page.getByRole('button', { name: 'Contabilizar' }).click()
    await page.waitForURL(/\/polizas\/[0-9a-f-]{36}$/, { timeout: 10000 })
  })

  await step(page, 'Panel: KPIs del período y hora de actualización', async () => {
    await page.goto(BASE + '/panel')
    await page.waitForTimeout(1500)
    const t = await page.locator('body').textContent()
    assert(/Actualizado a las/.test(t), 'no se ve "Actualizado a las"')
    const ok = /1,350\.50/.test(t) && /350\.25/.test(t) && /1,000\.25/.test(t)
    assert(ok, 'KPIs esperados ingresos 1,350.50 gastos 350.25 utilidad 1,000.25')
  })

  await step(page, 'Pólizas: filtro por cuenta y por fechas, Limpiar filtros', async () => {
    await page.goto(BASE + '/polizas')
    await page.waitForTimeout(1200)
    const before = (await page.getByRole('row').count()) - 1
    await pick(page, 'Cuenta', 'bancos', /^1102 · /)
    await page.waitForTimeout(1000)
    const byAccount = (await page.getByRole('row').count()) - 1
    await page.getByRole('button', { name: 'Limpiar filtros' }).click()
    await page.getByLabel('Desde').fill('2026-12-11')
    await page.waitForTimeout(1000)
    const byDate = (await page.getByRole('row').count()) - 1
    await page.getByLabel('Hasta').fill('2026-12-01')
    await page.waitForTimeout(400)
    const invalid = await page.locator('body').textContent()
    await page.getByRole('button', { name: 'Limpiar filtros' }).click()
    assert(byAccount >= 1 && byAccount < before, `por cuenta: ${byAccount} de ${before}`)
    assert(byDate === 2, `desde 11/dic: ${byDate}`)
    assert(/anterior|posterior|antes|después/i.test(invalid), 'rango invertido sin aviso')
    return `total ${before}, Bancos ${byAccount}, desde 11-dic ${byDate}`
  })

  await step(page, 'Reversa: fecha fuera del período bloqueada; dentro, se reversa', async () => {
    await page.goto(entryUrl)
    await page.getByRole('button', { name: 'Reversar' }).click()
    const d = dialog(page)
    await d.getByLabel('Fecha').fill('2027-01-05')
    await page.waitForTimeout(200)
    assert(await d.getByRole('button', { name: 'Confirmar reversa' }).isDisabled(), 'acepta fecha fuera del período')
    await d.getByLabel('Fecha').fill('2026-12-11')
    await d.getByRole('button', { name: 'Confirmar reversa' }).click()
    await page.waitForTimeout(2500)
    const t = await page.locator('body').textContent()
    assert(/revers/i.test(t), 'no se ve la reversa en la pantalla')
    assert(/Historial/.test(t), 'no aparece la tarjeta Historial')
  })

  await step(page, 'Cerrar período', async () => {
    await page.goto(BASE + '/periodos')
    await page.waitForTimeout(800)
    await page.getByRole('button', { name: 'Cerrar Diciembre 2026' }).click()
    const d = dialog(page)
    await d.getByRole('button', { name: 'Cerrar período' }).click()
    await page.waitForTimeout(2000)
    const alerts = await d.getByRole('alert').allTextContents().catch(() => [])
    assert(!(await d.isVisible().catch(() => false)), 'el diálogo sigue abierto: ' + alerts.join(' '))
    await page.getByRole('button', { name: 'Solicitar reapertura de Diciembre 2026' }).waitFor({ timeout: 5000 })
  })

  await step(page, 'Póliza nueva en período cerrado no se ofrece', async () => {
    await page.goto(BASE + '/polizas/nueva')
    await page.waitForTimeout(1200)
    const t = await page.locator('body').textContent()
    const btn = page.getByRole('button', { name: 'Contabilizar' })
    const blocked = !(await btn.count()) || (await btn.isDisabled())
    assert(blocked, 'Contabilizar está activo con el período cerrado')
    return t.match(/[^.]*(cerrad|abiert)[^.]*\./i)?.[0] || ''
  })

  await step(page, 'Solicitar reapertura', async () => {
    await page.goto(BASE + '/periodos')
    await page.getByRole('button', { name: 'Solicitar reapertura de Diciembre 2026' }).click()
    const d = dialog(page)
    await d.getByLabel('Motivo').fill('Falta registrar la factura de renta de diciembre')
    await d.getByRole('button', { name: 'Enviar solicitud' }).click()
    await d.waitFor({ state: 'detached', timeout: 8000 })
    await page.waitForTimeout(800)
    const t = await page.locator('body').textContent()
    assert(/Solicitudes de reapertura pendientes/.test(t), 'no aparece la tarjeta de pendientes')
    assert(!(await page.getByRole('button', { name: 'Aprobar' }).count()), 'quien solicita puede aprobar su propia solicitud')
  })

  // Segundo administrador: se agrega por SQL (la web no tiene invitaciones de usuarios).
  const companyId = sql(`select id from empresas where nombre='${COMPANY}'`)
  const otherId = sql(`select id from usuarios where correo='${SECOND_EMAIL}'`)
  sql(`insert into membresias (id_publico, usuario_id, empresa_id, rol, activo, otorgado_en) values (gen_random_uuid(), ${otherId}, ${companyId}, 'admin', true, now())`)

  const ctx2 = await browser.newContext({ viewport: { width: 1360, height: 900 } })
  const page2 = await ctx2.newPage()
  await step(page2, 'Otro administrador aprueba la reapertura', async () => {
    await page2.goto(BASE + '/login')
    await page2.getByLabel('Correo').fill(SECOND_EMAIL)
    await page2.getByLabel('Contraseña').fill(SECOND_PASSWORD)
    await page2.getByRole('button', { name: /iniciar|entrar/i }).click()
    await page2.waitForURL(/panel|seleccionar-empresa/, { timeout: 10000 })
    if (!page2.url().includes('seleccionar-empresa')) await page2.goto(BASE + '/seleccionar-empresa')
    await page2.getByText(COMPANY).click()
    await page2.waitForURL(/panel/)
    await page2.goto(BASE + '/periodos')
    await page2.waitForTimeout(1000)
    await page2.getByRole('button', { name: 'Aprobar' }).first().click()
    const d = dialog(page2)
    await d.getByLabel('Nota de la resolución').fill('Procede')
    await d.getByRole('button', { name: 'Aprobar y reabrir' }).click()
    await d.waitFor({ state: 'detached', timeout: 8000 })
    await page2.waitForTimeout(1000)
    await page2.getByRole('button', { name: 'Cerrar Diciembre 2026' }).waitFor({ timeout: 5000 })
  })

  await step(page, 'El solicitante ve el período reabierto al volver a la pestaña', async () => {
    await page.goto(BASE + '/periodos')
    await page.waitForTimeout(1000)
    await page.getByRole('button', { name: 'Cerrar Diciembre 2026' }).waitFor({ timeout: 5000 })
  })

  await step(page, 'Auditoría: operaciones y filtro', async () => {
    await page.goto(BASE + '/auditoria')
    await page.waitForTimeout(1500)
    const t = await page.locator('body').textContent()
    const ops = ['revers', 'cierre|cerr', 'reapertura']
    const missing = ops.filter((o) => !new RegExp(o, 'i').test(t))
    assert(!missing.length, 'no aparecen: ' + missing.join(', '))
    assert(/Tú/.test(t), 'no se marca al usuario actual como "Tú"')
    return `${(await page.getByRole('row').count()) - 1} eventos`
  })

  await step(page, 'Sesión vencida con captura abierta: volver a entrar y guardar sin perder datos', async () => {
    await page.goto(BASE + '/polizas/nueva')
    await page.waitForTimeout(1200)
    await selectByText(page, 'Tipo de comprobante', 'DIA')
    await page.getByLabel('Fecha').fill('2026-12-11')
    await page.getByLabel('Descripción', { exact: true }).fill('Renta de diciembre')
    await pick(page, 'Cuenta de la línea 1', 'gastos', /^5101 · /)
    await page.getByLabel('Debe de la línea 1').fill('8,000.00')
    await pick(page, 'Cuenta de la línea 2', 'bancos', /^1102 · /)
    await page.getByLabel('Haber de la línea 2').fill('8000')
    const uid = sql(`select id from usuarios where correo='${EMAIL}'`)
    sql(`delete from sesiones_usuario where usuario_id=${uid}`)
    execSync(`${process.env.REDIS_CLI || 'redis-cli'} flushall`)
    await page.getByRole('button', { name: 'Contabilizar' }).click()
    const d = page.getByRole('dialog', { name: 'Tu sesión venció' })
    await d.waitFor({ timeout: 8000 })
    await page.screenshot({ path: `${S}${String(n).padStart(2, '0')}-a.png` })
    await d.getByLabel('Contraseña').fill(PASS)
    await d.getByRole('button', { name: 'Volver a entrar' }).click()
    await d.waitFor({ state: 'detached', timeout: 8000 })
    assert((await page.getByLabel('Descripción', { exact: true }).inputValue()) === 'Renta de diciembre', 'se perdió la descripción')
    assert((await page.getByLabel('Debe de la línea 1').inputValue()) === '8,000.00', 'se perdió el importe')
    await page.getByRole('button', { name: 'Contabilizar' }).click()
    await page.waitForURL(/\/polizas\/[0-9a-f-]{36}$/, { timeout: 10000 })
  })

  // Aviso por inactividad: reloj falso para no esperar 25 minutos.
  const ctx3 = await browser.newContext({ viewport: { width: 1360, height: 900 } })
  const page3 = await ctx3.newPage()
  await page3.clock.install()
  await step(page3, 'Aviso de inactividad a los 25 minutos y "Seguir conectado"', async () => {
    await login(page3, EMAIL, PASS, COMPANY)
    await page3.goto(BASE + '/polizas/nueva')
    await page3.waitForTimeout(1200)
    await page3.getByLabel('Descripción', { exact: true }).fill('Captura en curso')
    await page3.clock.fastForward('26:00')
    await page3.waitForTimeout(500)
    const banner = page3.getByRole('status').filter({ hasText: /sesión/i })
    await banner.waitFor({ timeout: 5000 })
    const text = await banner.textContent()
    await page3.getByRole('button', { name: 'Seguir conectado' }).click()
    await page3.waitForTimeout(1500)
    assert(!(await banner.count()), 'el aviso no se quita tras "Seguir conectado"')
    assert((await page3.getByLabel('Descripción', { exact: true }).inputValue()) === 'Captura en curso', 'se perdió la captura')
    return text
  })

  await step(page, 'Errores de consola durante el guion', async () => {
    const relevant = errors.filter((e) => !/401|Failed to load resource/.test(e))
    assert(!relevant.length, relevant.slice(0, 3).join(' | '))
    return `${errors.length} mensajes (401/recursos esperados)`
  })

  fs.writeFileSync(`${SHOTS}/resultados.json`, JSON.stringify({ email: EMAIL, company: COMPANY, results }, null, 2))
  console.log(`\n${results.filter((r) => r.ok).length}/${results.length} pasos pasaron`)
  await browser.close()
})().catch((e) => { console.error(e); process.exit(1) })
