# structured-estimation

## Purpose

Generar estimaciones de proyectos como un objeto tipado (`EstimationResult`) con schema garantizado por el proveedor LLM, validación de coherencia interna de negocio, y exposición como respuesta JSON tipada (no-streaming) por el endpoint `POST /estimate`. El LLM deja de ser una caja que produce texto libre y pasa a ser una función con tipo de retorno.

## Requirements

### Requirement: Tipo de retorno estructurado para la estimación

El servicio de estimación SHALL devolver un objeto tipado `EstimationResult`. `EstimationResult` MUST contener un discriminador `Status` (`EstimationStatus`: `Estimated`, `OutOfScope`, `InsufficientInfo`), un resumen (`Summary`), totales (`TotalDurationWeeks`, `TotalCostEur`, `ConfidencePct`) y una lista de fases (`Phases`). Cuando `Status == Estimated`, el resultado MUST contener al menos una fase y totales coherentes; cuando `Status` es `OutOfScope` o `InsufficientInfo`, `Phases` MUST estar vacía, los totales MUST ser `0`, y `Summary` MUST explicar por qué no se estima. El JSON Schema enviado al LLM MUST derivarse de este tipo (vía MEAI) y MUST permitir la forma degradada (fases vacías y totales en `0`).

#### Scenario: Estimación normal llega tipada con Status=Estimated

- **WHEN** la descripción es un proyecto de software estimable y el LLM responde correctamente
- **THEN** el `EstimationResult` tiene `Status == Estimated`, una o más fases y totales que cuadran

#### Scenario: La forma degradada es representable

- **WHEN** el modelo declina estimar (fuera de scope o info insuficiente) devolviendo `Phases` vacía y totales en `0`
- **THEN** la respuesta deserializa sin error y NO viola el schema (la forma degradada es legal)

### Requirement: Reintento ante incumplimiento del schema

Cuando el LLM devuelve una respuesta que no respeta el JSON Schema, el servicio (vía MEAI) SHALL reintentar automáticamente antes de fallar. Si tras los reintentos la respuesta sigue sin deserializar, el servicio MUST propagar una excepción explícita en lugar de devolver un objeto con campos vacíos.

#### Scenario: JSON inválido se reintenta

- **WHEN** el modelo devuelve JSON que no encaja con el schema
- **THEN** MEAI reintenta la llamada antes de rendirse

#### Scenario: Fallo tras agotar reintentos

- **WHEN** la deserialización sigue fallando tras los reintentos
- **THEN** se lanza una excepción de deserialización y el endpoint responde con un error explícito (no un cuerpo con datos vacíos)

### Requirement: Validación de coherencia interna de negocio

Sobre el `EstimationResult` ya deserializado, el sistema SHALL aplicar `EstimationResultValidator` (FluentValidation) de forma **condicionada al `Status`**. Cuando `Status == Estimated`, las reglas MUST incluir: `Phases` no vacía, suma de `DurationWeeks` cuadra con `TotalDurationWeeks` (±1 semana) y suma de `CostEur` cuadra con `TotalCostEur` (±5%, con `TotalCostEur == 0` exigiendo suma de fases `0`). Cuando `Status` es `OutOfScope` o `InsufficientInfo`, las reglas MUST exigir `Phases` vacía, totales en `0` y `Summary` no vacío. Un resultado válido con `Status != Estimated` NO es un error: es una degradación con gracia.

#### Scenario: Estimación coherente pasa la validación

- **WHEN** un resultado `Estimated` tiene fases cuyas sumas cuadran con los totales
- **THEN** la validación pasa y el resultado se sirve

#### Scenario: Declinación válida NO se trata como error

- **WHEN** un resultado tiene `Status == OutOfScope`, `Phases` vacía, totales en `0` y un `Summary` explicativo
- **THEN** la validación pasa y el endpoint responde `200` (no un error)

#### Scenario: Estimación incoherente falla la validación

- **WHEN** un resultado `Estimated` tiene fases cuyas sumas NO cuadran con los totales
- **THEN** la validación falla y dispara el reintento de contenido (capability `estimation-guardrails`)

### Requirement: Endpoint POST devuelve JSON tipado, no SSE

El endpoint `/estimate` SHALL ser un `POST` que recibe el `EstimationRequest` en el **cuerpo JSON** (no por query string, ya que sin SSE no hay restricción de `EventSource`/GET). Los enums (`ProjectType`, `DetailLevel`, `OutputFormat`) MUST aceptarse como cadenas (p. ej. `"WebSaaS"`). SHALL devolver una respuesta JSON tipada `EstimationResponse` (que encapsula `EstimationResult`, la `CallMetadata` de la llamada y `PromptVersion`) mediante `Results.Ok`, y NO MUST emitir un flujo `text/event-stream`. Cuando el `EstimationResult` devuelto por el LLM falla la validación de coherencia de negocio (`EstimationResultValidator`), el endpoint MUST responder `502 Bad Gateway` (no `500`), porque la respuesta incoherente proviene del proveedor upstream y no de un fallo del servidor. El endpoint MUST documentar el contrato con `.Accepts<EstimationRequest>("application/json")`, `.Produces<EstimationResponse>(200)`, `.ProducesProblem(400)`, `.ProducesProblem(502)` y `.ProducesProblem(503)`.

#### Scenario: Petición válida devuelve 200 con el resultado tipado

- **WHEN** llega un `POST /estimate` con un `EstimationRequest` válido en el cuerpo y el LLM responde correctamente
- **THEN** el endpoint responde `200 OK` con un cuerpo JSON con la forma de `EstimationResponse` (`result`, `metadata`, `promptVersion`)

#### Scenario: Petición inválida devuelve 400

- **WHEN** el `EstimationRequest` del cuerpo no pasa `EstimationRequestValidator`
- **THEN** el endpoint responde `400 Bad Request` con el mensaje del primer error y no llama al LLM

#### Scenario: Verbo GET ya no se admite

- **WHEN** se hace `GET /estimate`
- **THEN** el endpoint responde `405 Method Not Allowed`

#### Scenario: Resultado incoherente devuelve 502

- **WHEN** el LLM devuelve un `EstimationResult` que no pasa `EstimationResultValidator` (p. ej. los totales no cuadran con la suma de las fases)
- **THEN** el endpoint responde `502 Bad Gateway` con el mensaje del primer error de validación y no devuelve el resultado

#### Scenario: Todos los proveedores caídos devuelve 503

- **WHEN** la cadena de failover agota todos los proveedores y lanza `ServiceDegradedException`
- **THEN** el endpoint responde `503 Service Unavailable`

### Requirement: El servicio siempre devuelve el shape rico

El servicio de IA SHALL devolver siempre `EstimationResult` (el shape rico) y NUNCA una forma específica de presentación. El `OutputFormat` del `EstimationRequest` MUST tratarse únicamente como una pista para el prompt (`system.j2`), no como un selector del tipo de retorno del servicio. La elección de presentación (tabla, narrativa, etc.) MUST vivir en el frontend.

#### Scenario: OutputFormat no cambia el tipo de retorno

- **WHEN** el `EstimationRequest` indica `PhasesTable`, `LineItems` o `Narrative`
- **THEN** el servicio devuelve siempre un `EstimationResult` con la misma forma; solo varía el contenido del `Summary`/`Assumptions` según el prompt

#### Scenario: La presentación vive en el frontend

- **WHEN** el frontend recibe el `EstimationResponse`
- **THEN** decide cómo renderizarlo (tabla a partir de `phases`, o narrativa a partir de `summary`) sin que el servicio IA conozca el formato de presentación

### Requirement: Caché y metadata preservadas sobre el objeto tipado

El sistema SHALL conservar el comportamiento de caché Redis y de recogida de metadata sobre el flujo no-streaming. El `CachedEstimationDecorator` MUST cachear el `EstimationResult` completo (serializado) bajo la misma estrategia de clave (incluido `modelFingerprint`). La metadata (`CallMetadata`: proveedor, modelo, tokens de entrada/salida, `FinishReason`, coste, duración, `FromCache`) MUST recogerse desde `ChatResponse<EstimationResult>`, registrarse en métricas una sola vez, y **devolverse al cliente dentro de `EstimationResponse.Metadata`** para que el frontend pueda mostrar qué modelo/proveedor resolvió la estimación.

#### Scenario: Cache hit devuelve el objeto cacheado

- **WHEN** existe una entrada en caché para la clave de la petición
- **THEN** se devuelve el `EstimationResult` deserializado desde caché sin llamar al LLM, registrando el hit en métricas

#### Scenario: Cache miss cachea el resultado completo

- **WHEN** no existe entrada en caché y el LLM responde
- **THEN** el resultado tipado completo se serializa y se guarda en caché con su TTL, y se registra el miss

#### Scenario: Métricas de coste y tokens se registran una vez

- **WHEN** la llamada al LLM completa (no desde caché)
- **THEN** se registran tokens, coste, `FinishReason` y duración una única vez a partir de `ChatResponse<EstimationResult>`

### Requirement: Failover entre proveedores sobre retorno tipado

El `ProviderFailoverPipeline` SHALL mantener el failover ordenado entre proveedores con la nueva firma `Task<EstimationResult>`. Si un proveedor falla de forma transitoria, el pipeline MUST reintentar según la estrategia de backoff y, si se agotan los intentos, MUST caer al siguiente proveedor. Si todos los proveedores fallan, MUST lanzarse `ServiceDegradedException`.

#### Scenario: Caída a proveedor secundario

- **WHEN** el proveedor primario falla con un error recuperable tras agotar reintentos
- **THEN** el pipeline invoca al siguiente proveedor registrado y devuelve su `EstimationResult`

#### Scenario: Todos los proveedores agotados

- **WHEN** ningún proveedor logra producir un `EstimationResult` válido
- **THEN** el pipeline lanza `ServiceDegradedException`
