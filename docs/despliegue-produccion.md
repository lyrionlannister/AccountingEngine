# Despliegue de producción (EsQuadra)

El `compose.yaml` base es para desarrollo local. Producción se levanta siempre con el override:

```bash
docker compose -f compose.yaml -f compose.prod.yaml up -d
```

El override garantiza: API en `Production` (sin OpenAPI/Scalar), Postgres y Redis sin puertos publicados, TLS en el nginx de borde (80 redirige a 443), web servida detrás del mismo borde, proxy de `/hubs`, contenedores sin root, `read_only`, `cap_drop: ALL`, `no-new-privileges` y límites de recursos.

## Antes de desplegar

1. `.env` con secretos reales y únicos: `JWT_SIGNING_KEY` (base64 de 32+ bytes), `MFA_ENCRYPTION_KEY` (base64 de 32 bytes, distinta de la de JWT), contraseñas de Postgres/Redis y del rol de aplicación.
2. `ALLOWED_HOSTS` con el dominio real (nunca `*`) y `WEB_ORIGINS` con la URL https pública de la web (sin ella el API rechaza toda escritura del navegador).
3. `TLS_CERT_DIR` apuntando a una carpeta con `fullchain.pem` y `privkey.pem` vigentes; renovar antes de que venzan.
4. Correo saliente: `SMTP_HOST`, `SMTP_PORT`, `SMTP_USER`, `SMTP_PASSWORD` y `EMAIL_FROM`; y `PUBLIC_BASE_URL` con la URL https pública de la web, que va en los enlaces de esos correos. El override no arranca sin host, remitente ni URL.
5. Crear el primer administrador de plataforma con `PLATFORM_ADMIN_EMAIL`/`PLATFORM_ADMIN_PASSWORD` y retirar ambas variables tras el primer arranque.
6. Firewall del servidor: solo 80/443 abiertos; Postgres/Redis/API nunca expuestos.
7. Copias de seguridad de Postgres probadas (restauración ensayada) y cifrado en reposo del volumen.
8. Fijar imágenes por digest al construir la imagen de release (los tags actuales son versiones concretas; el digest se captura en el pipeline de release).

## Turnstile (registro)

- `TURNSTILE_SITE_KEY` y `TURNSTILE_SECRET_KEY` van juntas. Con solo la secreta, el API rechaza todo registro porque la web no muestra la verificación.
- La clave de sitio se incluye al construir la web: tras cambiarla hay que reconstruir (`up -d --build web`).
- El dominio público de la web debe estar autorizado en el widget de Cloudflare.

## Facturación electrónica (Colombia)

EsQuadra no habla con la DIAN: emite por el servicio de facturación electrónica, que asigna el número y el CUFE.

1. En ese servicio, dar de alta a EsQuadra como producto, con su clave de API (allá solo se guarda el hash), la dirección de avisos `https://<dominio>/api/invoicing/innoval/webhook` y un secreto de avisos.
2. Aquí, definir `INNOVAL_BASE_URL`, `INNOVAL_API_KEY` (la clave en claro) e `INNOVAL_WEBHOOK_SECRET` (el mismo secreto).
3. `INNOVAL_BASE_URL` recibe credenciales de los emisores: usar https o una red privada.
4. Cada empresa conecta su emisor en Facturación › Configuración. Sus credenciales pasan al servicio y no se guardan en EsQuadra.

Si un aviso se pierde, la factura queda «En validación» y se actualiza al consultarla desde la pantalla.

## Suscripciones (Colombia, Wompi)

1. Definir `WOMPI_ENVIRONMENT` (`sandbox` o `production`), `WOMPI_PUBLIC_KEY`, `WOMPI_PRIVATE_KEY`, `WOMPI_EVENTS_SECRET` y `WOMPI_INTEGRITY_SECRET`. Sin llaves, o con llaves de otro ambiente, el pago responde 503 y el resto de la aplicación sigue funcionando.
2. En el panel de Wompi, configurar la URL de eventos `https://<dominio>/api/billing/wompi/webhook`. Debe ser https y pública.
3. En producción, pedir al soporte de Wompi que active 3D Secure en las fuentes de pago.

Los planes y precios están en la sección `Billing` de `appsettings.json` y se pueden cambiar por entorno (`Billing__Plans__0__Price`). Un cambio de precio no afecta las suscripciones ya contratadas. No hay cobro automático por fecha: el cobro pendiente se hace desde la pantalla de suscripción.

## Recordatorios

| Variable | Valor por defecto | Qué hace |
|---|---|---|
| `Notifications__WorkerEnabled` | `true` | Activa el aviso de recordatorios vencidos |
| `Notifications__WorkerIntervalSeconds` | `30` | Cada cuánto busca vencidos (mínimo 5) |
| `Notifications__WorkerBatchSize` | `50` | Máximo de vencidos por ciclo |
| `Notifications__AssignAllowedRoles__0`, `__1` | `Admin`, `Accountant` | Roles que pueden asignar a otra persona |
| `Notifications__DefaultTimeZoneId` | `America/Bogota` | Zona horaria de las preferencias nuevas |

## Base de datos: mínimo privilegio y RLS

- La API conecta como `motor_contable_app` (no dueño de las tablas): las políticas RLS por empresa (`app.company_id`, migración `20261216063000`) le aplican. Nunca conectar la API como el usuario dueño/migrador.
- Cada módulo acepta su propia cadena (`ConnectionStrings__Users`, `__Companies`, `__Auth`, `__Accounting`) y cae a `ConnectionStrings__Default` si no se define. Para mínimo privilegio real, crear un rol por módulo con permisos solo sobre sus tablas y definir las cuatro cadenas; el rol único actual ya no tiene TRUNCATE/REFERENCES/TRIGGER ni UPDATE/DELETE sobre auditorías.
- Para comprobarlo en el servidor: con el rol de aplicación, `SET app.company_id` a otra empresa debe devolver cero filas contables.
