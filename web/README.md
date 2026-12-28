# EsQuadra: cliente web

Aplicación de navegador de EsQuadra: contabilidad, facturación electrónica, suscripción, recordatorios y administración de la empresa. Consume la API de `api/` por HTTP; no decide permisos ni totales, los muestra.

React 19, TypeScript, Vite y Tailwind CSS 4.

## Levantarla

Necesita Node 22, pnpm y la API con su nginx en `http://localhost:8080` (ver el [README](../README.md) de la raíz).

```bash
pnpm install
pnpm dev
```

El servidor de Vite reenvía `/api` y `/hubs` a ese nginx. La dirección que abras en el navegador debe estar en `WEB_ORIGINS`, en el `.env` de la raíz: si no, la API rechaza toda operación que guarde datos.

Para mostrar la verificación anti-abuso del registro en desarrollo, define `VITE_TURNSTILE_SITE_KEY` en `web/.env.local`. Sin ella, no aparece.

## Comandos

| Comando | Qué hace |
|---|---|
| `pnpm dev` | Servidor de desarrollo |
| `pnpm lint` | Revisión con oxlint |
| `pnpm test` | Pruebas con Vitest y Testing Library |
| `pnpm build` | Revisión de tipos y versión de producción en `dist/` |
| `pnpm preview` | Sirve `dist/` en local |

## Organización

Cada carpeta de `src/` es un área:

| Carpeta | Contenido |
|---|---|
| `accounting/` | Pólizas, cuentas, balanza, períodos, apertura, cierres y auditoría contable |
| `invoicing/` | Facturación electrónica |
| `billing/` | Suscripción a EsQuadra |
| `notifications/` | Recordatorios y avisos |
| `companies/` | Empresas y miembros |
| `users/`, `auth/` | Registro, recuperación de cuenta, ingreso, sesión y verificación en dos pasos |
| `audit/` | Registro de accesos |
| `layout/` | Encabezado, menú y estructura de las pantallas |
| `ui/` | Componentes compartidos |
| `lib/` | Peticiones a la API, consultas y formularios |

Dentro de cada área: `components/`, `constants/`, `hooks/`, `pages/`, `props/`, `types/` y `utils/`, solo las que use. Las pruebas están en `tests/`, con las mismas áreas.

- **Peticiones:** todas pasan por `src/lib/http.ts` y los hooks de `src/lib/hooks/`. La sesión viaja en una cookie que el código no puede leer.
- **Colores:** solo por token, definidos en `src/index.css` para tema claro y oscuro.
- **Términos por país:** `src/companies/constants/terminology.ts` cambia los nombres entre México y Colombia.

## Producción

`Dockerfile` construye la aplicación y la sirve con nginx. La política de contenido está en `nginx.conf`: un servicio externo nuevo debe agregarse ahí. El despliegue se explica en [despliegue-produccion.md](../docs/despliegue-produccion.md).
