# Recordatorios y notificaciones in-app (Fase 1)

Módulo independiente de la IA: es la base que el agente MCP usará en fases siguientes
(crear recordatorios por voz/texto llamará a los mismos servicios).

## Qué hace

- Recordatorios propios y asignados: crear, editar, completar, cancelar y posponer
  (15 min, 1 hora o mañana a la misma hora local). Recurrencia diaria, semanal,
  mensual o anual; al avisar una ocurrencia recurrente se crea la siguiente.
- Fecha/hora se guarda en UTC con la zona IANA del usuario; la recurrencia y el
  «mañana» se calculan en hora local, no sumando UTC fijo.
- Campana en el encabezado con contador de no leídas, lista desplegable y marcar
  leídas; pantalla `/recordatorios` con próximos, recurrentes y completados.
- Eventos del sistema por el mismo módulo: cobro de suscripción fallido y factura
  rechazada avisan a los Admin activos de la empresa, sin duplicar si el evento se
  repite (clave de deduplicación por evento).

## Aislamiento y permisos

- Todo lleva empresa; un usuario solo ve sus recordatorios y los asignados a él.
- **Admin no ve los recordatorios personales ajenos por defecto** (privacidad);
  cambiarlo sería una decisión de producto explícita.
- Todos los roles pueden crear recordatorios propios. Asignar a otro usuario exige
  rol permitido en `Notifications:AssignAllowedRoles` (default `Admin`, `Accountant`)
  y el asignado recibe aviso. El selector de asignado en pantalla se puebla con el
  listado de miembros, que hoy solo puede leer Admin; Accountant puede asignar por
  API pero en pantalla no verá el selector hasta que exista un listado para su rol.

## Worker

`ReminderWorker` (BackgroundService) reclama vencidos con `FOR UPDATE SKIP LOCKED`
(una sola instancia avisa), crea la notificación in-app con clave de deduplicación
`reminder:{id}:{vencimiento}` (no avisa dos veces) y respeta las horas silenciosas
del usuario posponiendo el aviso hasta que termina el silencio, salvo recordatorios
marcados urgentes. Si el usuario apagó los avisos de recordatorios, no se crea
notificación pero el recordatorio queda avisado y la serie continúa.

## Configuración (sección `Notifications`, variables de entorno con `__`)

| Variable | Default | Qué hace |
|---|---|---|
| `Notifications__WorkerEnabled` | `true` | Apaga el worker sin tocar código |
| `Notifications__WorkerIntervalSeconds` | `30` | Cada cuánto busca vencidos (mínimo 5) |
| `Notifications__WorkerBatchSize` | `50` | Máximo de vencidos por ciclo |
| `Notifications__AssignAllowedRoles__0` / `__1` | `Admin` / `Accountant` | Roles que pueden asignar a otro |
| `Notifications__DefaultTimeZoneId` | `America/Bogota` | Zona por defecto de preferencias nuevas |

Preferencias por usuario y empresa: horas silenciosas (inicio/fin, puede cruzar
medianoche), avisos de recordatorios on/off, avisos del sistema on/off, zona horaria.

## Defaults reversibles pendientes de Luis

1. Asignables a otro usuario si el rol lo permite, con aviso a quien recibe.
2. Canal in-app primero; correo y WhatsApp no entran en esta fase.
3. Horas silenciosas por usuario configurables.
4. Asignar exige Admin/Accountant; Admin no ve recordatorios personales ajenos.

## Qué falta

- Canales correo y WhatsApp: la interfaz `INotificationChannel` ya existe y el
  canal in-app es una implementación; los demás serán adaptadores nuevos sin
  tocar servicios.
- Agente MCP (fases 2+ del diseño): herramientas de lectura, escritura con
  aprobación y recordatorios creados por el agente (`ReminderSource.Agent` ya
  existe en el modelo).
- Regenerar migración/snapshot EF con `dotnet ef` en la PC de Luis: la migración
  `20261226180000_AddRemindersNotifications` es manual, consistente con las
  configuraciones y con `Down`, igual que facturación y billing.
