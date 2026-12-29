# AccountingEngine

Motor contable multiempresa (partida doble) en C#/.NET, pensado como núcleo de una plataforma SaaS contable con México y Colombia como primeros mercados objetivo. El motor es independiente de cualquier módulo comercial (facturación, créditos, etc.): esos módulos se integran contra sus casos de uso, nunca contra su esquema.

## Stack

**API** (`api/`)
- .NET 10 (ASP.NET Core Web API)
- PostgreSQL 18 vía EF Core / Npgsql
- Redis (sesiones, módulo `Auth`)
- xUnit + Testcontainers para pruebas de integración

**Web** (`web/`)
- React 19 + TypeScript + Vite
- Tailwind CSS v4, react-router
- Vitest + Testing Library, oxlint

**Desktop** (`desktop/`)
- Avalonia UI 12 (.NET 10) + CommunityToolkit.Mvvm
- xUnit para pruebas

## Arquitectura

Monolito modular: cada módulo vive en `api/src/<Módulo>/` con su propio `Domain/`, `Services/` (casos de uso + interfaces de repositorio), `Repositories/`/`Persistence/`/`Configurations/` (EF Core) y `DependencyInjection.cs`. `api/src/Api/` es el composition root (Controllers, autenticación, manejo de errores).

Módulos actuales:

| Módulo | Responsabilidad |
|---|---|
| `Companies` | Tenant, empresa, membership (vincula un usuario de `Users` a una empresa con un rol) — contexto de empresa activa por request |
| `Users` | Identidad de usuario |
| `Auth` | Login, sesiones (JWT + Redis con failover a Postgres) |
| `Accounting` | Núcleo contable: catálogo de cuentas, asientos, períodos, saldos, auditoría |

Dos clientes consumen la API: `web/` (navegador) y `desktop/` (aplicación de escritorio). Ambos exponen el mismo dominio (panel financiero, pólizas) con su propio stack de UI, organizados por módulo en carpetas planas por tipo (`components/`, `props`/ViewModels, `pages`/Views, etc.).

## Cómo levantar el proyecto

### API + infraestructura

```bash
cp .env.example .env   # completar POSTGRES_PASSWORD, JWT_SIGNING_KEY, REDIS_PASSWORD
docker compose up --build
```

Esto levanta `postgres`, `redis`, `api` y `nginx` (expuesto en `HTTP_PORT`, por defecto 8080). Las migraciones de EF Core no se aplican automáticamente al arrancar la app — se corren aparte con `dotnet ef database update` por módulo.

Las migraciones se aplican en este orden, una por módulo: **Companies → Users → Auth → Accounting**.

```bash
cd api
dotnet ef database update --project src/Companies/Companies.csproj  --startup-project src/Api/Api.csproj --context CompaniesDbContext
dotnet ef database update --project src/Users/Users.csproj          --startup-project src/Api/Api.csproj --context UsersDbContext
dotnet ef database update --project src/Auth/Auth.csproj            --startup-project src/Api/Api.csproj --context AuthDbContext
dotnet ef database update --project src/Accounting/Accounting.csproj --startup-project src/Api/Api.csproj --context AppDbContext
```

La cadena de conexión va en `ConnectionStrings__Default` (variable de entorno, nunca en `appsettings.json`). La migración de Accounting crea la extensión `btree_gist`, que impide el solapamiento de períodos; el rol que migra necesita el privilegio `CREATE` sobre la base. También carga el catálogo inicial de monedas (MXN, COP y USD).

### Cliente web

```bash
cd web
pnpm install
pnpm dev
```

### Cliente desktop

```bash
cd desktop/AccountingEngine.Desktop
dotnet run
```

## Endpoints de la API

Todas las rutas de empresa (`/api/companies/{companyPublicId}/...`) exigen JWT y membresía activa en esa empresa. Si el usuario no la tiene, la respuesta es **404**, no 403, para no revelar que la empresa existe. Los listados devuelven `{ items, page, pageSize, totalItems, totalPages }`: `page` empieza en 1 y `pageSize` va de 50 por defecto a 100 como máximo. Los errores son `ProblemDetails` en español. Roles: **A** = Admin, **C** = Accountant (contador), **V** = Viewer (consulta).

| Método | Ruta (`/api/companies/{companyPublicId}` + …) | Filtros / cuerpo | Roles |
|---|---|---|---|
| POST | `/api/users/register`, `/api/auth/login`, `/api/auth/logout` | registro e inicio y cierre de sesión (JWT) | público / autenticado |
| GET | `/api/companies` (mis empresas) | `page`, `pageSize` | cualquier usuario |
| GET | `/api/companies/{companyPublicId}` | — | A, C, V |
| PUT | `/api/companies/{companyPublicId}` | `name` (solo el nombre; país y moneda base no se editan) | A |
| GET | `/accounts` | `parent`, `nature`, `type`, `isActive` | A, C, V |
| GET | `/accounts/{publicId}` | — | A, C, V |
| POST | `/accounts` | `code`, `name`, `nature`, `type`, `parentPublicId?` (cuenta de agrupación), `allowsPosting`, `requiresCostCenter`, `requiresParty` | A |
| PUT | `/accounts/{publicId}` | como el alta sin `code` (el código no cambia; con movimientos solo cambian nombre y exigencias) | A |
| POST | `/accounts/{publicId}/deactivation` · `/activation` | desactivar se rechaza con subcuentas activas o borradores vivos que la usen | A |
| GET / POST | `/cost-centers`, `/parties` | GET: `isActive` · POST: `code`, `name` | GET: A, C, V · POST: A |
| GET | `/cost-centers/{publicId}`, `/parties/{publicId}`, `/voucher-types/{publicId}` | — | A, C, V |
| GET / POST | `/voucher-types` | GET: `isActive` · POST: `code`, `name`, `numberingMode` (`Automatic`/`Manual`) | GET: A, C, V · POST: A |
| PUT | `/cost-centers/{publicId}`, `/parties/{publicId}` | `name` (el código no cambia) | A |
| PUT | `/voucher-types/{publicId}` | `name`, `numberingMode` (con comprobantes registrados la numeración queda fija) | A |
| POST | `/{maestro}/{publicId}/deactivation` · `/activation` | desactivar se rechaza si borradores vivos usan el registro | A |
| GET | `/accounting-periods` | `status` | A, C, V |
| GET | `/accounting-periods/{publicId}` | — | A, C, V |
| POST | `/accounting-periods` | `name`, `startDate`, `endDate` (no puede solaparse con otro período ni caer en un ejercicio cerrado) | A |
| GET | `/accounting-periods/{publicId}/close-checklist` | precondiciones de cierre: bloqueantes (las del cierre) y avisos (borradores descuadrados, facturas en borrador/rechazadas del rango, reaperturas pendientes) | A, C, V |
| POST | `/accounting-periods/{publicId}/closure` | — | A |
| POST | `/accounting-periods/{publicId}/reopen-requests` | `reason` (no en un ejercicio cerrado) | A, C |
| POST | `/period-reopen-requests/{publicId}/resolution` | `approve`, `notes?` (nadie resuelve su propia solicitud) | A |
| GET | `/fiscal-year-closings` | — (todos los cierres, del más reciente al más antiguo) | A, C, V |
| POST | `/fiscal-year-closings` | `year`, `retainedEarningsAccountPublicId` (capital, admite movimientos), `voucherTypePublicId` (numeración automática). Lleva ingresos y gastos a cero con una póliza por moneda al 31/12, pasa el resultado a la cuenta de utilidad y cierra el último período; los demás períodos del año deben estar cerrados | A |
| GET | `/opening-balances` | `period` (obligatorio) | A, C, V |
| POST | `/opening-balances` | Apertura en bloque: `accountingPeriodPublicId`, `currencyCode`, `lines[]` con `accountPublicId` y `debitAmount` o `creditAmount`. Debe cuadrar, solo en período abierto, una sola por empresa | A |
| GET | `/journal-entries` | `period`, `voucherType`, `status`, `from`, `to`, `account`, `q` | A, C, V |
| GET | `/journal-entries/{publicId}` | — (líneas con código y nombre de cuenta) | A, C, V |
| POST | `/journal-entries` | cabecera + líneas en **una sola moneda**, débitos = créditos | A, C |
| POST | `/journal-entries/{publicId}/reversal` | `entryDate`, `description` | A, C |
| GET | `/accounting-periods/{periodPublicId}/accounts/{accountPublicId}/balance-snapshot` | — (movimientos y saldo inicial arrastrado, por separado) | A, C, V |
| POST | `/accounting-periods/{periodPublicId}/accounts/{accountPublicId}/balance-snapshot/recalculation` | — | A, C |
| GET | `/trial-balance` | `period` (obligatorio); el saldo inicial incluye la apertura y los movimientos de períodos anteriores; devuelve también `totals` del período completo | A, C, V |
| GET | `/audit-trail` | `entry`, `operation`, `from`, `to` (fechas UTC) | A, C, V |
| GET | `/api/currencies` (catálogo global) | `isActive` | autenticado |
| GET | `/api/exchange-rates` (catálogo global) | `from`, `to`, `date` | autenticado |

Monedas y tipos de cambio son catálogos globales sin alta por API; las monedas se cargan por migración. Todas las altas, ediciones y desactivaciones de maestros y las operaciones contables quedan registradas en `/audit-trail`. La campana de notificaciones se refresca en vivo por el hub de sesiones (`notification_created`, grupo por usuario) y conserva su sondeo como respaldo.

## Pruebas

### API

```bash
cd api
dotnet format AccountingEngine.slnx --verify-no-changes
dotnet test AccountingEngine.slnx
```

Las pruebas de integración (`*.IntegrationTests`, `Accounting.ApiTests`) levantan PostgreSQL/Redis reales vía Testcontainers — requieren Docker o Podman corriendo.

### Web

```bash
cd web
pnpm lint
pnpm test
pnpm build
```

### Desktop

```bash
cd desktop
dotnet test AccountingEngine.Desktop.Tests
```

## Licencia

[PolyForm Noncommercial 1.0.0](LICENSE).
