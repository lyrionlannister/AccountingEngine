# Agente de IA — herramientas MCP internas de lectura (pieza 2)

Catálogo interno de herramientas en `api/src/Accounting/Ai/Tools/`: lo que el
agente puede consultar de la empresa activa, sin escritura, sin chat y sin
transporte MCP externo todavía. Las herramientas llaman a los mismos
servicios que las pantallas (nunca a controladores HTTP ni a repositorios),
así que heredan validaciones y aislamiento por empresa.

## Piezas

- `AgentToolContracts.cs` — ficha de herramienta (nombre, descripción,
  esquema JSON cerrado, permiso, riesgo), contexto (empresa + usuario),
  resultado con pantalla fuente, interfaces segregadas `IReadAgentTool` /
  `IWriteAgentTool`, límites y puerto de auditoría.
- `AgentToolRegistry.cs` — catálogo desde DI; valida nombres sin repetir,
  riesgo coherente con la interfaz y esquema `type: object` con
  `additionalProperties: false`. Solo la lectura se le ofrece al modelo
  (`ReadToolDefinitionsForModel`, mismo formato del puerto LLM).
- `AgentToolExecutor.cs` — puerta única de ejecución y auditoría en log
  estructurado.
- `AgentToolArguments.cs` — lectura estricta de argumentos: lista blanca de
  campos, ids públicos GUID, fechas `yyyy-MM-dd`, textos y límites acotados.
  Todo rechazo trae código estable y mensaje en español.
- Herramientas por módulo: `BalanceReadTools.cs`, `JournalEntryReadTools.cs`,
  `MasterDataReadTools.cs`. Agregar una es una clase nueva más su registro en
  `DependencyInjection.cs`.

## Catálogo (solo lectura, riesgo `Read`)

| Herramienta | Servicio que reusa | Pantalla fuente |
|---|---|---|
| `consultar_saldos` | saldos + cuentas + períodos | `/balanza` |
| `balance_comprobacion` | saldos (balanza) | `/balanza` |
| `libro_mayor` | libro mayor | `/libro-mayor?account=…` |
| `buscar_comprobantes` | comprobantes (consulta) | `/polizas` |
| `detalle_comprobante` | comprobantes (consulta) | `/polizas/{id}` |
| `buscar_terceros` | terceros (búsqueda por código/nombre) | `/maestros?tab=parties` |
| `buscar_cuentas` | cuentas PUC (búsqueda por código/nombre) | `/cuentas` |
| `resumen_panel` | panel del día | `/panel` |

Permisos: `AccountingRead`, `MastersRead` y `DashboardRead`; hoy los cumplen
Admin, Accountant y Viewer, igual que las pantallas que leen. El mapeo
permiso → roles vive en `AgentToolPermissions`.

## Aislamiento y permisos

1. El contexto de la llamada (empresa + usuario) debe coincidir con la
   empresa activa ya resuelta contra la membresía
   (`ICurrentCompanyContext`). El rol sale de esa membresía, nunca de quien
   pide la llamada: el agente solo puede lo que el usuario que lo invoca
   puede.
2. La herramienta pasa esa empresa al servicio existente, que filtra por
   ella igual que en la pantalla. Lo de otra empresa responde
   `no_encontrado` (o lista vacía en búsquedas con filtro ajeno), sin
   confirmar que existe.
3. Denegar por defecto: rol desconocido, contexto que no coincide o
   herramienta inexistente no tocan datos.

La escritura está declarada (`IWriteAgentTool`, riesgo
`WriteWithApproval`, aprobación humana en la firma) pero sin
implementaciones: el ejecutor la rechaza aunque se registrara una. Nada de
contabilizar, reversar, cerrar ni borrar por agente, según el diseño.

## Límites y auditoría

- Filas: 25 por defecto (50 en balanza/libro mayor), techo 50–100 según
  herramienta; pedir más se rechaza, no se recorta en silencio. La
  respuesta declara `Truncated` cuando hay más páginas y el detalle de
  comprobante acota líneas a 200 declarando el recorte.
- Argumentos JSON ≤ 8192 caracteres; respuesta serializada ≤ 65536, si no
  se pide acotar filtros. Texto de búsqueda ≤ 100 caracteres, con patrón
  ILIKE escapado (`%` y `_` literales).
- Auditoría de cada llamada, también las denegadas: empresa, usuario,
  herramienta, resultado, nombres de parámetros (nunca valores), filas y
  duración, en log estructurado. Persistirla en tabla queda para cuando el
  chat/MCP externo la necesite consultar.

## Cambios en servicios existentes

- `AccountBalanceSnapshotsQueryService` resuelve período/cuenta por id
  público dentro de la empresa (`GetSnapshotByPublicIdsAsync`,
  `GetTrialBalanceByPeriodPublicIdAsync`), para que las herramientas no
  toquen repositorios.
- `PartiesService.SearchAsync` y `AccountsService.SearchAsync`: búsqueda por
  código/nombre con el mismo recorte y escape del buscador global; el patrón
  ILIKE baja al repositorio, que sigue filtrando por empresa.

Defaults reversibles: límites de filas/tamaño de arriba, permisos de lectura
para los tres roles y auditoría solo en log.
