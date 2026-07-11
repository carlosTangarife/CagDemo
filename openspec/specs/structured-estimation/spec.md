# structured-estimation

## Purpose

Generate project estimates as a typed object (`EstimationResult`) with a schema guaranteed by the LLM provider, internal business-coherence validation, and exposure as a typed (non-streaming) JSON response by the `POST /estimate` endpoint. The LLM stops being a box that produces free text and becomes a function with a typed return.
## Requirements
### Requirement: Structured return type for the estimation

The estimation service SHALL return a typed `EstimationResult` object. `EstimationResult` MUST contain a `Status` discriminator (`EstimationStatus`: `Estimated`, `OutOfScope`, `InsufficientInfo`), a summary (`Summary`), totals (`TotalDurationWeeks`, `TotalCostEur`, `ConfidencePct`) and a list of phases (`Phases`). When `Status == Estimated`, the result MUST contain at least one phase and coherent totals; when `Status` is `OutOfScope` or `InsufficientInfo`, `Phases` MUST be empty, the totals MUST be `0`, and `Summary` MUST explain why no estimate is produced. The JSON Schema sent to the LLM MUST be derived from this type (via MEAI) and MUST allow the degraded shape (empty phases and totals at `0`).

#### Scenario: A normal estimate arrives typed with Status=Estimated

- **WHEN** the description is an estimable software project and the LLM responds correctly
- **THEN** the `EstimationResult` has `Status == Estimated`, one or more phases, and totals that add up

#### Scenario: The degraded shape is representable

- **WHEN** the model declines to estimate (out of scope or insufficient info) by returning an empty `Phases` and totals at `0`
- **THEN** the response deserializes without error and does NOT violate the schema (the degraded shape is legal)

### Requirement: Retry on schema violation

When the LLM returns a response that does not comply with the JSON Schema, the service (via MEAI) SHALL retry automatically before failing. If after the retries the response still does not deserialize, the service MUST propagate an explicit exception instead of returning an object with empty fields.

#### Scenario: Invalid JSON is retried

- **WHEN** the model returns JSON that does not match the schema
- **THEN** MEAI retries the call before giving up

#### Scenario: Failure after exhausting retries

- **WHEN** deserialization still fails after the retries
- **THEN** a deserialization exception is thrown and the endpoint responds with an explicit error (not a body with empty data)

### Requirement: Internal business-coherence validation

Over the already-deserialized `EstimationResult`, the system SHALL apply `EstimationResultValidator` (FluentValidation) **conditioned on `Status`**. When `Status == Estimated`, the rules MUST include: non-empty `Phases`, the sum of `DurationWeeks` matches `TotalDurationWeeks` (±1 week), and the sum of `CostEur` matches `TotalCostEur` (±5%, with `TotalCostEur == 0` requiring a phase sum of `0`). When `Status` is `OutOfScope` or `InsufficientInfo`, the rules MUST require empty `Phases`, totals at `0`, and a non-empty `Summary`. A valid result with `Status != Estimated` is NOT an error: it is a graceful degradation.

#### Scenario: A coherent estimate passes validation

- **WHEN** an `Estimated` result has phases whose sums match the totals
- **THEN** validation passes and the result is served

#### Scenario: A valid decline is NOT treated as an error

- **WHEN** a result has `Status == OutOfScope`, empty `Phases`, totals at `0`, and an explanatory `Summary`
- **THEN** validation passes and the endpoint responds `200` (not an error)

#### Scenario: An incoherent estimate fails validation

- **WHEN** an `Estimated` result has phases whose sums do NOT match the totals
- **THEN** validation fails and triggers the content retry (capability `estimation-guardrails`)

### Requirement: POST endpoint returns typed JSON, not SSE

The `/estimate` endpoint SHALL be a `POST` that receives the `EstimationRequest` in the **JSON body** (not via query string, since without SSE there is no `EventSource`/GET restriction). The enums (`ProjectType`, `DetailLevel`, `OutputFormat`) MUST be accepted as strings (e.g. `"WebSaaS"`). It SHALL return a typed `EstimationResponse` JSON response (which wraps `EstimationResult`, the call's `CallMetadata`, and `PromptVersion`) via `Results.Ok`, and MUST NOT emit a `text/event-stream` stream. When the `EstimationResult` returned by the LLM fails the business-coherence validation (`EstimationResultValidator`), the endpoint MUST respond `502 Bad Gateway` (not `500`), because the incoherent response comes from the upstream provider and not from a server failure. The endpoint MUST document the contract with `.Accepts<EstimationRequest>("application/json")`, `.Produces<EstimationResponse>(200)`, `.ProducesProblem(400)`, `.ProducesProblem(502)` and `.ProducesProblem(503)`.

#### Scenario: A valid request returns 200 with the typed result

- **WHEN** a `POST /estimate` arrives with a valid `EstimationRequest` in the body and the LLM responds correctly
- **THEN** the endpoint responds `200 OK` with a JSON body shaped as `EstimationResponse` (`result`, `metadata`, `promptVersion`)

#### Scenario: An invalid request returns 400

- **WHEN** the `EstimationRequest` in the body does not pass `EstimationRequestValidator`
- **THEN** the endpoint responds `400 Bad Request` with the message of the first error and does not call the LLM

#### Scenario: The GET verb is no longer supported

- **WHEN** a `GET /estimate` is made
- **THEN** the endpoint responds `405 Method Not Allowed`

#### Scenario: An incoherent result returns 502

- **WHEN** the LLM returns an `EstimationResult` that does not pass `EstimationResultValidator` (e.g. the totals do not match the sum of the phases)
- **THEN** the endpoint responds `502 Bad Gateway` with the message of the first validation error and does not return the result

#### Scenario: All providers down returns 503

- **WHEN** the failover chain exhausts all providers and throws `ServiceDegradedException`
- **THEN** the endpoint responds `503 Service Unavailable`

### Requirement: The service always returns the rich shape

The AI service SHALL always return `EstimationResult` (the rich shape) and NEVER a presentation-specific form. The `OutputFormat` of the `EstimationRequest` MUST be treated solely as a hint for the prompt (`system.j2`), not as a selector of the service's return type. The presentation choice (table, narrative, etc.) MUST live in the frontend.

#### Scenario: OutputFormat does not change the return type

- **WHEN** the `EstimationRequest` indicates `PhasesTable`, `LineItems` or `Narrative`
- **THEN** the service always returns an `EstimationResult` with the same shape; only the content of `Summary`/`Assumptions` varies according to the prompt

#### Scenario: Presentation lives in the frontend

- **WHEN** the frontend receives the `EstimationResponse`
- **THEN** it decides how to render it (a table from `phases`, or narrative from `summary`) without the AI service knowing the presentation format

### Requirement: Cache and metadata preserved over the typed object

The system SHALL preserve the exact-match (Redis) cache behavior and the metadata collection over the non-streaming flow, now with **two** chained cache decorators. The exact-match decorator — renamed from `CachedEstimationDecorator` to `ExactMatchCacheDecorator` — MUST cache the complete (serialized) `EstimationResult` in Redis under the same key strategy (including `modelFingerprint`), with no behavior change. The metadata (`CallMetadata`: provider, model, input/output tokens, `FinishReason`, cost, duration, `FromCache`) MUST be collected from `ChatResponse<EstimationResult>`, recorded in metrics exactly once, and **returned to the client inside `EstimationResponse.Metadata`** so the frontend can show which model/provider resolved the estimate.

`CallMetadata` MUST gain two **additive** fields: `CacheKind` (enum `{ None, Exact, Semantic }`) and `SimilarityScore` (`double?`, null except on a semantic hit). `FromCache` is retained for backward compatibility and MUST be derived consistently from `CacheKind != None`. The public `EstimationResponse` envelope (Result, Metadata, PromptVersion) does NOT change — only fields are added to `CallMetadata`. An exact hit MUST be tagged `CacheKind.Exact`; a semantic hit `CacheKind.Semantic` with its `SimilarityScore`; an uncached LLM call `CacheKind.None`.

#### Scenario: An exact cache hit returns the cached object

- **WHEN** an entry exists in the exact-match (L1) cache for the request key
- **THEN** the `EstimationResult` deserialized from cache is returned without calling the LLM, recording the hit in metrics, with `CallMetadata.CacheKind == Exact` and `FromCache == true`

#### Scenario: A cache miss caches the complete result

- **WHEN** no exact cache entry and no usable semantic hit exist, and the LLM responds
- **THEN** the complete typed result is serialized and stored in both caches per their TTL, and the miss is recorded, with `CallMetadata.CacheKind == None`

#### Scenario: A semantic hit is reflected in the metadata

- **WHEN** a semantic (L2) hit serves a cached result in enforce mode
- **THEN** `CallMetadata.CacheKind == Semantic` and `SimilarityScore` contains the similarity score of the served neighbor

#### Scenario: Cost and token metrics are recorded once

- **WHEN** the LLM call completes (not from cache)
- **THEN** tokens, cost, `FinishReason` and duration are recorded exactly once from `ChatResponse<EstimationResult>`

### Requirement: Provider failover over the typed return

The `ProviderFailoverPipeline` SHALL maintain ordered failover across providers with the new `Task<EstimationResult>` signature. If a provider fails transiently, the pipeline MUST retry according to the backoff strategy and, if the attempts are exhausted, MUST fall through to the next provider. If all providers fail, `ServiceDegradedException` MUST be thrown.

#### Scenario: Fall through to a secondary provider

- **WHEN** the primary provider fails with a recoverable error after exhausting retries
- **THEN** the pipeline invokes the next registered provider and returns its `EstimationResult`

#### Scenario: All providers exhausted

- **WHEN** no provider manages to produce a valid `EstimationResult`
- **THEN** the pipeline throws `ServiceDegradedException`

