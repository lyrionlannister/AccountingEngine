# EsQuadra Colombia — suscripción con Wompi (sandbox)

Capa comercial para empresas de Colombia: planes parametrizables, suscripción por empresa, método de
pago tokenizado, cobro recurrente, webhook firmado y cancelación. México no tiene pasarela todavía:
la pantalla lo avisa y el API rechaza el checkout con 422.

## Variables de entorno exactas

Las llaves van solo en el entorno del servidor, nunca en el repo ni en el chat. En sandbox son las
`pub_test_` / `prv_test_` / `test_events_` / `test_integrity_` del dashboard de Wompi
(Desarrollo → Programadores → Secretos para integración técnica):

```
Billing__Wompi__Environment=sandbox
Billing__Wompi__PublicKey=pub_test_...
Billing__Wompi__PrivateKey=prv_test_...
Billing__Wompi__EventsSecret=test_events_...
Billing__Wompi__IntegritySecret=test_integrity_...
```

Sin llaves o con prefijos de otro ambiente, checkout y webhook fallan cerrados con 503 y el resto de
la aplicación sigue funcionando.

Planes y precios viven en la sección `Billing` de `appsettings.json` y se pueden cambiar sin
recompilar, también por entorno (p. ej. `Billing__Plans__0__Price=59900`). Los valores actuales
(Esencial $49.900, Crecimiento $99.900, Escala $199.900 COP/mes, 14 días de prueba, gracia 5 días)
son **defaults reversibles pendientes de decisión de Luis**, no precios aprobados. Cambiar el precio
en configuración no reescribe suscripciones ya contratadas: cada una guarda foto de su plan.

## Cómo probar en sandbox

1. Pon las 5 variables de arriba con las llaves **sandbox** y levanta API + web.
2. Aplica la migración `20261226170000_AddBillingSubscriptions` (manual, consistente con las
   configuraciones EF; pendiente regenerar migración y snapshot con `dotnet ef` en PC, igual que
   facturación electrónica).
3. En el dashboard de Wompi (sandbox) configura la URL de eventos:
   `https://<tu-dominio>/api/billing/wompi/webhook` — debe ser HTTPS público. En local sin dominio
   público el webhook no llega; el cobro igual se resuelve por la respuesta síncrona y por
   «Cobrar ahora», pero el evento queda sin probar hasta exponer la URL.
4. Entra con una empresa de Colombia como Admin y abre **Suscripción** en el menú.
5. Elige plan, acepta términos y tratamiento de datos de Wompi y registra una tarjeta de prueba:
   - `4242 4242 4242 4242` — aprobada (cualquier fecha futura y CVC de 3 dígitos).
   - `4111 1111 1111 1111` — rechazada.
   - `2303 7799 5100 0446` — challenge 3DS en sandbox (elige APPROVED / DECLINED / ERROR en el iframe).
   - `2303 7799 5100 0354` — error de autenticación 3DS.
6. Primera vez: queda en prueba gratuita sin cobrar. «Cobrar ahora» fuerza el cobro del periodo para
   ver el flujo completo en sandbox. Cancelar programa la cancelación al fin del periodo.

La tarjeta se tokeniza en el navegador directo contra Wompi; a EsQuadra solo llega el token. En base
de datos se guarda el id de la fuente de pago, marca, últimos 4 y vencimiento. Nunca número ni CVC.

## Qué hace el webhook

`POST /api/billing/wompi/webhook` (público, con rate limit): verifica el checksum SHA256 con el
secreto de eventos leyendo `signature.properties` de cada evento, exige ambiente `test` en sandbox,
cruza monto y moneda contra el cobro guardado y re-consulta la transacción a Wompi antes de aplicar
el estado. Eventos repetidos responden `already_processed`; fuera de orden no retroceden un cobro
aprobado. Responde siempre 200 con el resultado salvo firma inválida (400) o pasarela sin configurar
(503).

## Pendiente antes de producción

- Cuenta Wompi a nombre de INNOVAL TECH S.A.S. (hoy personal): conversión por soporte con RUT,
  certificado CCB, cédula y cuenta bancaria a nombre del NIT. Sin eso no hay cobro real de la empresa.
- Llaves de producción (`pub_prod_`/`prv_prod_`/`prod_events_`/`prod_integrity_`) y
  `Billing__Wompi__Environment=production`, con URL de eventos de producción separada.
- Activación de 3D Secure en fuentes de pago en producción: la documentación de Wompi pide
  solicitarla por soporte; en sandbox se simula sin activación. Sin 3DS, las fuentes quedan
  disponibles sin autenticación y los cobros automáticos pierden la protección 3RI (Mastercard).
- Factura electrónica DIAN de la suscripción cobrada (habilitar facturador o proveedor por API).
- Worker de cobro automático por fecha: hoy el cobro debido se intenta al registrar método, al
  refrescar 3DS y con «Cobrar ahora»; falta el job que recorra `NextChargeAt` vencidos y reintentos
  de gracia sin intervención.
- Precios y límites definitivos de planes (decisión de Luis) y pasarela para México tras la misma
  interfaz por país.
- Regenerar migración/snapshot EF y correr la suite .NET completa en PC/CI (en la VM no hay dotnet).
