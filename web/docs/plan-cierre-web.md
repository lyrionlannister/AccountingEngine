# Plan de cierre de la plataforma web

Estado al 11 de diciembre de 2026, rama `claude/loving-sagan-dhbny3`. Las siete fases están terminadas. Las fases 1 a 7 se
verificaron en pantalla contra el API real (Postgres, Redis y el API .NET levantados en local). El guion de la
fase 7 terminó con 25 de 25 pasos en verde.

## Qué quedó, fase por fase

| Fase | Qué se entregó | Cómo se verificó |
| --- | --- | --- |
| 1. Integridad de captura | El punto es el separador decimal. La coma solo se acepta como separador de miles bien agrupado (`1,500.50`); `100,50` se rechaza y se explica. Los importes se convierten a centavos con enteros. Los selectores de cuenta, centro de costo, tercero y tipo traen todas las páginas del catálogo y tienen búsqueda (Combobox). El cliente HTTP corta a los 30 s y explica la falta de conexión, el tiempo agotado y las respuestas que no son JSON. Al contabilizar, apertura y reversa se vuelve a revisar que las cuentas sigan activas. La fecha de la reversa se valida contra el período. El error anterior se borra al reintentar. | En pantalla, sobre una empresa con 134 cuentas: la cuenta 134 se busca y se elige, `100,50` no se guarda y en la base queda `100.50`, la reversa con fecha fuera del período o con una cuenta inactiva no manda nada, una página HTML 502 y el API caído se explican sin perder la captura, y el tiempo agotado salta a los 30 s. |
| 2. Altas de maestros | Alta de cuentas (con cuenta de agrupación, naturaleza sugerida por el tipo y las exigencias de centro de costo y tercero), alta de períodos (con el siguiente sugerido y aviso de encimados) y alta de centros de costo, terceros y tipos de comprobante (numeración automática o manual). Cuando el tipo de comprobante es manual, la póliza pide el folio. | Guion, pasos 3 a 8 y 12. |
| 3. Reapertura y auditoría | Solicitar reapertura (Admin y Contador). Lista de solicitudes pendientes con Aprobar y Rechazar, oculta para quien hizo la solicitud. Página `/auditoria` con filtros, y "Historial" en el detalle de cada póliza. | Guion, pasos 19 a 22: un segundo admin aprueba y quien solicitó ve el período reabierto. |
| 4. Frescura y panel | Las consultas se recargan al volver a la pestaña cuando los datos tienen más de 15 s. El panel suma la balanza completa, muestra "Actualizado a las…" y tiene el botón Actualizar. Avisa si faltan cálculos y lleva a Períodos cuando no hay período. | Guion, pasos 2, 14 y 21. |
| 5. Usabilidad de listas | Cuentas: búsqueda, filtros, conteo y Limpiar filtros. Pólizas: filtros por cuenta y por rango de fechas (el rango invertido se avisa), tipo, búsqueda y Limpiar filtros (conserva el período). | Guion, pasos 7 y 15. |
| 6. Sesión en el navegador | Aviso a los 25 min de inactividad y 5 min antes de que venza el token, con el botón "Seguir conectado". Si la sesión vence, se abre el diálogo "Tu sesión venció": se vuelve a entrar con la contraseña sin salir de la pantalla y lo capturado se conserva. | Guion, pasos 23 y 24: la sesión se borra con la póliza a medio capturar, se vuelve a entrar y se contabiliza sin volver a teclear nada. |
| 7. Aceptación | `web/scripts/aceptacion-cierre.cjs` (ver abajo). | 25 de 25 pasos. |

## Decisiones que tomé

Donde el plan dejaba la decisión abierta, elegí la opción más segura.

1. **La coma en importes** (confirmada con Luis): el punto es el decimal. La coma solo vale como separador de miles en grupos de tres; cualquier otro uso se rechaza con la explicación en pantalla. Nunca se adivina.
2. **Catálogos completos solo en la web** (confirmada con Luis): se piden todas las páginas de 100 en paralelo, sin cambiar el API. Si falla una página, se considera que falla todo el catálogo: es mejor un error con "Reintentar" que una lista incompleta que parece completa.
3. **El selector muestra 50 opciones a la vez** y avisa "Se muestran X de N…" para pedir que se escriba más.
4. **Revisar las cuentas al enviar**: antes de contabilizar, guardar la apertura o reversar, se consulta cada cuenta usada. Si alguna ya no está activa, ya no admite movimientos o no existe, no se envía nada. En la póliza se limpian esas líneas y se recarga el catálogo. La reversa no se puede corregir desde la web y así lo dice, porque el API no permite reactivar cuentas.
5. **Tiempo de espera de 30 s.** El mensaje pide consultar la lista antes de repetir, porque un envío que tardó demasiado pudo haberse guardado.
6. **Sesión** (fase 6): no construí la renovación del token, porque depende del backend (no hay endpoint de refresh). La web avisa antes de que venza y, cuando vence, pide la contraseña en un diálogo que no se cierra con Escape ni con clic afuera, sin desmontar la pantalla. Así no se pierde lo capturado. Lo que falló porque la sesión venció no se reintenta solo: el mensaje dice "no se guardó nada, repite la acción", para no duplicar registros. Si quien vuelve a entrar es el mismo usuario, se conserva la empresa activa; si es otro, se limpia.
7. **Escape cierra solo el diálogo de arriba**, porque con dos diálogos abiertos se perdía la captura del de abajo.
8. **No se aprueba la solicitud propia**: la web oculta Aprobar y Rechazar a quien la hizo, aunque el API también lo rechazaría.
9. **Frescura**: se recarga al volver a la pestaña, sin sondeo periódico ni SignalR (ver dependencias). Mientras se recarga, se siguen mostrando los datos anteriores.
10. **Filtros en la URL**: cada cambio parte del último que se escribió, no del último que se pintó. Fue un fallo que encontró el guion: después de "Limpiar filtros", la cuenta quitada volvía a aparecer.
11. **Límite de intentos (429)**: se pide esperar en lugar de "intenta de nuevo", porque reintentar no ayuda.

## Dependencias fuera de la web (no resueltas aquí)

Backend (API):

- **No hay GET de solicitudes de reapertura.** La lista de pendientes se arma con la bitácora de auditoría, que no trae el período ni el motivo; el diálogo de aprobación lo advierte.
- **La auditoría no trae nombres de usuario.** La web muestra "Tú" o "Usuario N".
- **La reversa de pólizas con folio manual falla**, porque el cuerpo de la reversa no acepta `sequenceNumber`.
- **No hay forma de activar ni desactivar cuentas** (tampoco centros de costo y terceros).
- **No hay búsqueda de texto en cuentas.** La web filtra el catálogo completo en el navegador, lo cual sirve para miles de cuentas, no para cientos de miles.
- **No hay renovación de token (refresh).** Con esta web, una sesión dura como máximo una hora aunque haya actividad.
- **La apertura registra un evento de auditoría por cada línea** ("Apertura cargada" varias veces).
- **El 429 del limitador llega sin cuerpo ni `Retry-After`**, así que la web no puede decir cuánto falta.
- **Las migraciones usan `uuidv7()`**, que solo existe en Postgres 18. Para verificar en local se usó Postgres 16 con una función sustituta que no está en el repo.

Despliegue:

- **nginx solo pasa `/api/` al API.** El hub de SignalR `/hubs/sessions` no está publicado, así que la web no lo usa.
- **El proveedor de períodos de la web carga hasta `PERIODS_PAGE_SIZE` períodos.** Con muchos años de historia conviene paginarlo o filtrarlo desde el API.

Escritorio:

- **El cliente de escritorio no se tocó.** Las mismas reglas (coma, catálogos completos, sesión) quedan pendientes ahí.

## Guion de aceptación (fase 7)

`web/scripts/aceptacion-cierre.cjs` registra una empresa nueva y recorre el flujo completo en el navegador. Los requisitos y las variables están en el encabezado del archivo.

| # | Paso | Resultado |
| --- | --- | --- |
| 1 | Registro de empresa nueva e inicio de sesión | ✅ |
| 2 | Panel sin período: enlace "Ir a períodos" | ✅ |
| 3 | Alta de período desde la pantalla | ✅ |
| 4 | Período encimado: se avisa y no se puede crear | ✅ |
| 5 | Alta de 7 cuentas (agrupación, hijas y una que exige centro de costo) | ✅ |
| 6 | Código de cuenta repetido: se ve el error del API en el diálogo | ✅ |
| 7 | Búsqueda en cuentas | ✅ |
| 8 | Alta de centro de costo, tercero, tipo DIA automático y tipo ING manual | ✅ |
| 9 | Apertura con importes en formato `50,000.00`, `150000` y `200,000` | ✅ |
| 10 | `100,50` se rechaza con explicación y Contabilizar se desactiva | ✅ |
| 11 | Póliza con centro de costo; en la base queda `100.50` | ✅ |
| 12 | Póliza ING con folio manual 15 | ✅ |
| 13 | Póliza de gasto | ✅ |
| 14 | Panel: ingresos 1,350.50, gastos 350.25 y utilidad 1,000.25, con la hora de actualización | ✅ |
| 15 | Pólizas: filtro por cuenta, por fechas, rango invertido y Limpiar filtros | ✅ (falló en la primera corrida; ver abajo) |
| 16 | Reversa: fecha fuera del período bloqueada; dentro del período, se reversa y aparece en Historial | ✅ |
| 17 | Cerrar período | ✅ |
| 18 | Período cerrado: no se puede contabilizar | ✅ |
| 19 | Solicitar reapertura: quien la pide no puede aprobarla | ✅ |
| 20 | Otro admin aprueba la reapertura | ✅ (falló en la segunda corrida; ver abajo) |
| 21 | Quien solicitó ve el período reabierto | ✅ |
| 22 | Auditoría con reversa, cierre y reapertura, y el usuario actual como "Tú" | ✅ |
| 23 | La sesión vence a media captura; se vuelve a entrar y se contabiliza sin volver a teclear | ✅ |
| 24 | Aviso de inactividad a los 25 min; "Seguir conectado" lo quita y conserva la captura | ✅ |
| 25 | Sin errores de consola inesperados | ✅ |

### Qué falló en el guion y cómo quedó

- **Paso 15, filtros de pólizas.** Al poner "Desde" justo después de "Limpiar filtros", volvía el filtro de cuenta recién quitado, porque el segundo cambio partía de los parámetros del render anterior. Se corrigió en `use-query-params.ts`, con una prueba que reproduce la carrera.
- **Pasos 20, 23 y 24, inicio de sesión.** Tras varias corridas seguidas, el API respondió 429 (10 intentos cada 15 min por IP) y la web mostró "Ocurrió un error inesperado. Intenta de nuevo", que invita a empeorarlo. Ahora pide esperar. El límite es del backend y es correcto; el guion documenta que entre corridas hay que esperar o reiniciar el API.
- **Paso 23, mensaje detrás del diálogo.** El envío que falló por la sesión vencida mostraba "respondió de forma inesperada (código 401)". Ahora dice "Tu sesión venció y no se guardó nada. Vuelve a entrar y repite la acción."
- **Paso 24, texto.** La hora del aviso salía con doble punto ("02:57 a.m.."). Se corrigió.
- Las primeras fallas de los pasos 5 a 19 en la primera corrida fueron del propio guion (etiquetas repetidas fuera del diálogo, una expresión mal escrita para el folio), no de la web.

Después de las correcciones: **25 de 25** en tres corridas seguidas (dos con el guion de trabajo y una con el del repositorio). Pruebas unitarias e integración: 130 en verde; `tsc` y `oxlint` limpios.
