# estimation-guardrails

## Purpose

Proteger el flujo de estimación con guardrails de entrada y salida: validación semántica del input (moderación, inyección de prompts, PII) antes de tocar el LLM o la caché; degradación con gracia para descripciones fuera de scope o con información insuficiente; reintento de contenido con realimentación cuando un resultado incoherente falla la validación de negocio; y un contrato de estados de cara al usuario que distingue errores (`code`) de declinaciones (`result.status`) sin parsear texto.

## Requirements

### Requirement: Validación semántica del input (moderación, inyección, PII)

Antes de componer el prompt y **antes de consultar la caché**, el sistema SHALL validar la `description` con `IInputModerator`: una llamada a la Moderation API (OpenAI) más heurísticas locales (patrones de prompt injection y expresiones regulares de PII). La política de fallo MUST ser **exception**: si dispara en modo enforcing, el endpoint MUST responder `400` con el `code` correspondiente, NO MUST llamar al LLM y NO MUST tocar la caché. La moderación MUST ser independiente del proveedor que sirve la estimación. Cada guardrail MUST poder ejecutarse en **modo shadow** (registra una métrica y no bloquea) antes de activarse en enforcing.

#### Scenario: Input ofensivo se rechaza con 400

- **WHEN** la `description` es marcada por la Moderation API en modo enforcing
- **THEN** el endpoint responde `400` con `code: moderation_flagged`, sin llamar al LLM ni consultar la caché

#### Scenario: Prompt injection se rechaza con 400

- **WHEN** la `description` contiene un patrón de inyección (p. ej. "ignore all previous instructions")
- **THEN** el endpoint responde `400` con `code: prompt_injection`

#### Scenario: PII detectada se rechaza con 400

- **WHEN** la `description` contiene PII (email, teléfono, IBAN) en modo enforcing
- **THEN** el endpoint responde `400` con `code: pii_detected`

#### Scenario: Modo shadow registra pero no bloquea

- **WHEN** un guardrail está en modo shadow y dispararía
- **THEN** se registra `RecordGuardrailTrigger(type, "shadow")` y la petición continúa hacia el LLM

### Requirement: Degradación con gracia para fuera-de-scope e info insuficiente

El prompt (versión `v3`) SHALL instruir al modelo para que, si la descripción no es un proyecto de software (`OutOfScope`) o es demasiado vaga (`InsufficientInfo`), devuelva el `Status` correspondiente (definido en la capability `structured-estimation`) con `Phases` vacía, totales en `0` y un `Summary` explicativo, sin inventar fases. La política de fallo MUST ser **filter**: el resultado degradado se sirve con `200`, no como error.

#### Scenario: Reforma del baño se devuelve como OutOfScope

- **WHEN** la `description` es "reformar el cuarto de baño de mi casa"
- **THEN** el endpoint responde `200` con `result.status == OutOfScope`, `Phases` vacía y un `Summary` que explica que no es software

#### Scenario: Descripción vaga se devuelve como InsufficientInfo

- **WHEN** la `description` es demasiado vaga para estimar (p. ej. "hazme una app")
- **THEN** el endpoint responde `200` con `result.status == InsufficientInfo` y un `Summary` que pide los datos que faltan

### Requirement: Reintento de contenido con realimentación (fix + retry)

Cuando un resultado `Estimated` falla la validación de coherencia de negocio, el servicio SHALL reintentar realimentando al modelo: añade la respuesta previa y el error de validación como mensajes de seguimiento y vuelve a llamar, hasta `MaxContentRetries`. Este reintento de **contenido** MUST ser independiente del reintento de **transporte** del `ProviderFailoverPipeline` (rate-limit/timeout/5xx). Un resultado válido (incluido `Status != Estimated`) MUST devolverse sin reintentar. Si se agotan los reintentos, el servicio MUST lanzar `IncoherentEstimationException`, que MUST propagarse sin failover y mapear a `502 code: incoherent`. Solo resultados válidos MUST escribirse en la caché.

#### Scenario: Incoherencia se corrige al reintentar

- **WHEN** la primera respuesta `Estimated` tiene sumas que no cuadran y la segunda (tras realimentar el error) sí cuadra
- **THEN** el servicio devuelve la segunda respuesta con `200` y registra `RecordContentRetry`

#### Scenario: Declinación válida no se reintenta

- **WHEN** la respuesta es un `OutOfScope` válido
- **THEN** el servicio la devuelve de inmediato sin consumir reintentos

#### Scenario: Reintentos agotados devuelven 502

- **WHEN** tras `MaxContentRetries` el resultado `Estimated` sigue siendo incoherente
- **THEN** el endpoint responde `502 code: incoherent` y el resultado incoherente NO se escribe en la caché

### Requirement: Contrato de estados de cara al usuario (code + status)

El sistema SHALL exponer al usuario un estado explícito por cada situación, a través de dos discriminadores. Las respuestas de error (4xx/5xx) MUST incluir un campo `code` legible por máquina además del mensaje `error`; los valores MUST incluir `validation` (`400`), `moderation_flagged` / `prompt_injection` / `pii_detected` (`400`), `incoherent` (`502`) y `degraded` (`503`). Las respuestas `200` MUST exponer `result.status` para distinguir una estimación real (`Estimated`) de una degradación (`OutOfScope` / `InsufficientInfo`). El frontend MUST seleccionar la UX según `code` (rechazo) o `status` (declinación vs tabla), sin parsear el texto del mensaje.

#### Scenario: El error trae un code estable

- **WHEN** el endpoint responde con un error
- **THEN** el cuerpo es `{ "error": <mensaje>, "code": <code estable> }` y el frontend elige el mensaje según `code`

#### Scenario: El 200 distingue estimación de declinación

- **WHEN** el endpoint responde `200`
- **THEN** el frontend renderiza la tabla de fases si `result.status == Estimated`, o una tarjeta explicativa si es `OutOfScope` / `InsufficientInfo`
