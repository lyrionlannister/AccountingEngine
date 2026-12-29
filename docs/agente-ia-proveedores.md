# Agente de IA — proveedores LLM (pieza 1)

Puerto `ILlmProvider` en `api/src/Accounting/Ai/`: completar una conversación
con herramientas, capacidades declaradas como datos (herramientas, visión,
límites de contexto y salida) y consumo de tokens en cada respuesta. El
dominio y el agente hablan con el puerto; el HTTP de cada proveedor vive en su
adaptador (`Ai/OpenAi`, `Ai/Anthropic`), sin SDK. Agregar un proveedor es una
clase adaptadora nueva más su registro en `DependencyInjection.cs`; el puerto,
el registro y el agente no se tocan.

Streaming queda fuera de esta versión a propósito: meterlo en la interfaz
obligaría a cada adaptador a exponer eventos parciales que hoy ningún
consumidor necesita. Cuando la experiencia lo pida se agrega como interfaz
segregada aparte, para que quien no lo soporte no finja implementarlo.

## Configuración (entorno del servidor)

Sin proveedor o sin clave el agente **falla cerrado** (`LlmNotConfiguredException`)
y el resto de EsQuadra funciona igual. La clave es de la plataforma, nunca de
una empresa, y no se registra en logs ni sale en mensajes de error.

| Variable | Valor |
|---|---|
| `AI_PROVIDER` | `openai` \| `anthropic` (vacío = deshabilitado) |
| `OPENAI_API_KEY` / `ANTHROPIC_API_KEY` | Clave del proveedor activo |
| `OPENAI_MODEL` / `ANTHROPIC_MODEL` | Opcional; vacío usa el default del adaptador |
| `AI_TIMEOUT_SECONDS` | Timeout por llamada (default 60) |

Equivalentes directos del API: `Ai__Provider`, `Ai__OpenAi__ApiKey`,
`Ai__Anthropic__ApiKey`, `Ai__TimeoutSeconds`. También se pueden ajustar por
configuración la dirección base (`Ai__OpenAi__BaseUrl`, solo servidor) y los
límites de capacidad si se cambia el modelo (`Ai__OpenAi__MaxContextTokens`,
`Ai__OpenAi__MaxOutputTokens`, ídem Anthropic).

## Defaults reversibles (decidir antes de producción)

- Modelo OpenAI por defecto: `gpt-4.1-mini`; Anthropic: `claude-haiku-4-5`.
  Económicos, con herramientas y visión; se cambian por entorno sin recompilar.
- Tope de salida por petición si no se pide otro: 4.096 tokens, recortado a la
  capacidad declarada del proveedor.
- Timeout por llamada: 60 s. Sin reintentos automáticos en el adaptador: un
  429 o un 5xx vuelve como error tipado y quien llama decide (el consumo ya
  pudo haberse cobrado del lado del proveedor).
- Proveedor `fake` determinista para pruebas y desarrollo local sin clave;
  solo se activa con `Ai__Provider=fake` explícito, nunca como sustituto
  silencioso. No usar en producción.

## Errores tipados

`LlmNotConfiguredException`, `LlmCapabilityNotSupportedException`,
`LlmInvalidRequestException`, `LlmAuthenticationException` (401/403),
`LlmRateLimitException` (429, con `RetryAfter`), `LlmRequestRejectedException`
(otro 4xx), `LlmProviderUnavailableException` (red, timeout, 5xx) y
`LlmInvalidResponseException`. La misma petición inválida o fuera de capacidad
se rechaza igual en todo proveedor, antes de salir a la red.
