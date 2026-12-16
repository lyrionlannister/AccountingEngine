# Despliegue de producción (EsQuadra)

El `compose.yaml` base es para desarrollo local. Producción se levanta siempre con el override:

```bash
docker compose -f compose.yaml -f compose.prod.yaml up -d
```

El override garantiza: API en `Production` (sin OpenAPI/Scalar), Postgres y Redis sin puertos publicados, TLS en el nginx de borde (80 redirige a 443), web servida detrás del mismo borde, proxy de `/hubs`, contenedores sin root, `read_only`, `cap_drop: ALL`, `no-new-privileges` y límites de recursos.

## Antes de desplegar

1. `.env` con secretos reales y únicos: `JWT_SIGNING_KEY` (base64 de 32+ bytes), `MFA_ENCRYPTION_KEY` (base64 de 32 bytes, distinta de la de JWT), contraseñas de Postgres/Redis y del rol de aplicación.
2. `ALLOWED_HOSTS` con el dominio real (nunca `*`).
3. `TLS_CERT_DIR` apuntando a una carpeta con `fullchain.pem` y `privkey.pem` vigentes; renovar antes de que venzan.
4. Proveedor de correo configurado (`Email__SmtpHost` y credenciales) para verificación de correo y recuperación de contraseña; sin él, en producción los correos no salen.
5. Crear el primer administrador de plataforma con `PLATFORM_ADMIN_EMAIL`/`PLATFORM_ADMIN_PASSWORD` y retirar ambas variables tras el primer arranque.
6. Firewall del servidor: solo 80/443 abiertos; Postgres/Redis/API nunca expuestos.
7. Copias de seguridad de Postgres probadas (restauración ensayada) y cifrado en reposo del volumen.
8. Fijar imágenes por digest al construir la imagen de release (los tags actuales son versiones concretas; el digest se captura en el pipeline de release).
