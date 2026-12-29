# Agente de IA — escritura con aprobación humana (pieza 4)

Backend en `api/src/Accounting/Ai/Proposals/` y herramientas en
`Ai/Tools/WriteProposalTools.cs`. La IA propone, el motor dispone y la
persona confirma: una herramienta de escritura solo crea una **tarjeta
pendiente persistida**; el registro nace únicamente cuando la persona la
aprueba por API, ejecutando el servicio existente con sus validaciones
normales. Sin front todavía. Solo empresas de Colombia.

## Herramientas de escritura (segregadas de lectura)

`IWriteAgentTool` tiene un solo método, `ProposeAsync`: no existe método que
ejecute la escritura, así que ni el modelo ni un error del loop pueden crear
el registro sin aprobación. El registro de herramientas rechaza al arrancar
cualquier escritura que no declare `WriteWithApproval` (nunca directa), y al
modelo solo se le ofrecen las herramientas que su rol puede usar.

| Herramienta | Al aprobar crea | Permiso (espejo de la pantalla) |
|---|---|---|
| `crear_comprobante_borrador` | Borrador con `JournalEntryDraftsService`; **nunca contabiliza** (sin consecutivo, estado Draft, origen `agente-ia` + id de la tarjeta como referencia idempotente) | Admin, Accountant |
| `crear_tercero` | Tercero con `PartiesService` | Solo Admin |
| `programar_recordatorio` | Recordatorio con `RemindersService`, origen `Agent` | Admin, Accountant |

Viewer nunca propone ni aprueba escritura. Contabilizar, reversar, cerrar,
roles/permisos, datos fiscales, método de pago y borrar no existen como tipo
de propuesta ni como campo del payload (lista blanca estricta: un campo como
`contabilizar` se rechaza).

## Flujo y estados

`pendiente → (editar) → aprobar → ejecutando (reclamo atómico) → aprobada`
con el id del registro creado y su ruta. `rechazada` y `vencida` son finales
y no crean nada. Si el servicio rechaza la creación al aprobar (periodo
cerrado, código duplicado, referencia que ya no existe), la tarjeta vuelve a
`pendiente` con el motivo en español para editar y reintentar.

- **Idempotencia:** aprobar dos veces devuelve la misma tarjeta aprobada sin
  crear otro registro. Dos aprobaciones simultáneas no ejecutan dos veces:
  el reclamo es una actualización condicional en BD
  (`TryClaimAsync`); quien pierde recibe conflicto «se está aprobando» o la
  tarjeta ya aprobada. Un reclamo abandonado (proceso caído) se puede
  reclamar de nuevo tras `ClaimStaleMinutes` (10 min); el borrador además es
  idempotente por su referencia de origen.
- **Vencimiento:** la tarjeta vence a las `ExpiryHours` (72 h por defecto,
  `Ai__Proposals__ExpiryHours`); se marca vencida al leerla/actuar sobre
  ella. Editar no extiende el vencimiento.
- **Aislamiento:** empresa+usuario en cada consulta, filtro global por
  empresa y RLS en la tabla. Otra empresa u otro usuario responde 404; ni
  Admin aprueba tarjetas ajenas.
- **Recordatorio:** la fecha/hora viaja interpretada como hora local ISO
  completa (`yyyy-MM-ddTHH:mm`, sin offset) + zona IANA (defecto
  `America/Bogota`). La tarjeta muestra la interpretación en palabras
  («martes 29 de diciembre de 2026 a las 4:00 p. m. (America/Bogota)») y
  aprobarla es confirmarla. Hora sin fecha, ya pasada, inexistente o ambigua
  por cambio de hora se rechaza con el motivo; nunca se programa en silencio.
- **Referencias:** al proponer y editar se comprueba que tipo de
  comprobante, periodo, cuentas, centros de costo y terceros existen en la
  empresa activa (ids públicos, nunca internos) y que el código del tercero
  no esté usado; al aprobar el servicio revalida todo.

## API (empresa activa por ruta, membresía resuelta; sin membresía 404)

| Ruta | Qué hace |
|---|---|
| `GET .../agent-chat/proposals` | Tarjetas pendientes del usuario |
| `GET .../agent-chat/proposals/{publicId}` | Una tarjeta |
| `PUT .../agent-chat/proposals/{publicId}` | Edita el contenido (`{"payload": {...}}`); no crea nada |
| `POST .../agent-chat/proposals/{publicId}/approve` | Aprueba y crea; puede traer `payload` editado para editar+aprobar en una llamada |
| `POST .../agent-chat/proposals/{publicId}/reject` | Rechaza; no crea nada |

La respuesta del turno del chat trae `proposals` con las tarjetas propuestas
en ese turno y el detalle de la conversación trae las suyas; el replay
idempotente del turno devuelve las mismas tarjetas sin proponer de nuevo.
Errores en español: 404 no encontrada (o ajena), 403 rol insuficiente, 409
ya resuelta/vencida/en ejecución, 422 contenido inválido o creación
rechazada por el servicio (la tarjeta sigue pendiente).

## Auditoría

La fila de la tarjeta guarda quién propuso, quién aprobó/rechazó, cuándo,
contenido final, resultado y último error. Además, log estructurado por
evento (propuesta, edición, aprobación, rechazo, vencimiento, fallo) sin
payload, y el registro creado queda auditado por su servicio con actor
`agente-ia:usuario:{id}:propuesta:{id}`.

## Persistencia

Migración `AddAgentWriteProposals` (tabla `agente_propuestas_escritura`,
RLS por empresa, reversa que la elimina). Entidad en `Domain/Ai/`,
configuración en `Configurations/AgentChatConfigurations.cs`, todo el
EF/SQL en `AgentWriteProposalRepository.cs`.

## Defaults reversibles (pendientes de decisión)

Vencimiento 72 h, reclamo abandonado 10 min, máximo 100 líneas por borrador
propuesto, zona horaria por defecto America/Bogota, tercero solo Admin
(espejo de la pantalla actual), recordatorio solo para uno mismo (sin
asignación por el agente en esta pieza).
