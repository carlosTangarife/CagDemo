# estimation-guardrails

## Purpose

Protect the estimation flow with input and output guardrails: semantic input validation (moderation, prompt injection, PII) before touching the LLM or the cache; graceful degradation for out-of-scope descriptions or those with insufficient information; content retry with feedback when an incoherent result fails business validation; and a user-facing status contract that distinguishes errors (`code`) from declines (`result.status`) without parsing text.

## Requirements

### Requirement: Semantic input validation (moderation, injection, PII)

Before composing the prompt and **before consulting the cache**, the system SHALL validate the `description` with `IInputModerator`: a call to the (OpenAI) Moderation API plus local heuristics (prompt-injection patterns and PII regular expressions). The failure policy MUST be **exception**: if it fires in enforcing mode, the endpoint MUST respond `400` with the corresponding `code`, MUST NOT call the LLM, and MUST NOT touch the cache. Moderation MUST be independent of the provider serving the estimate. Each guardrail MUST be able to run in **shadow mode** (records a metric and does not block) before being switched to enforcing.

#### Scenario: Offensive input is rejected with 400

- **WHEN** the `description` is flagged by the Moderation API in enforcing mode
- **THEN** the endpoint responds `400` with `code: moderation_flagged`, without calling the LLM or consulting the cache

#### Scenario: Prompt injection is rejected with 400

- **WHEN** the `description` contains an injection pattern (e.g. "ignore all previous instructions")
- **THEN** the endpoint responds `400` with `code: prompt_injection`

#### Scenario: Detected PII is rejected with 400

- **WHEN** the `description` contains PII (email, phone, IBAN) in enforcing mode
- **THEN** the endpoint responds `400` with `code: pii_detected`

#### Scenario: Shadow mode records but does not block

- **WHEN** a guardrail is in shadow mode and would fire
- **THEN** `RecordGuardrailTrigger(type, "shadow")` is recorded and the request continues toward the LLM

### Requirement: Graceful degradation for out-of-scope and insufficient info

The prompt (version `v3`) SHALL instruct the model so that, if the description is not a software project (`OutOfScope`) or is too vague (`InsufficientInfo`), it returns the corresponding `Status` (defined in the `structured-estimation` capability) with empty `Phases`, totals at `0`, and an explanatory `Summary`, without inventing phases. The failure policy MUST be **filter**: the degraded result is served with `200`, not as an error.

#### Scenario: A bathroom remodel is returned as OutOfScope

- **WHEN** the `description` is "remodel my house's bathroom"
- **THEN** the endpoint responds `200` with `result.status == OutOfScope`, empty `Phases`, and a `Summary` explaining that it is not software

#### Scenario: A vague description is returned as InsufficientInfo

- **WHEN** the `description` is too vague to estimate (e.g. "build me an app")
- **THEN** the endpoint responds `200` with `result.status == InsufficientInfo` and a `Summary` asking for the missing data

### Requirement: Content retry with feedback (fix + retry)

When an `Estimated` result fails the business-coherence validation, the service SHALL retry by feeding the model back: it appends the previous response and the validation error as follow-up messages and calls again, up to `MaxContentRetries`. This **content** retry MUST be independent of the **transport** retry in the `ProviderFailoverPipeline` (rate-limit/timeout/5xx). A valid result (including `Status != Estimated`) MUST be returned without retrying. If the retries are exhausted, the service MUST throw `IncoherentEstimationException`, which MUST propagate without failover and map to `502 code: incoherent`. Only valid results MUST be written to the cache.

#### Scenario: Incoherence is corrected on retry

- **WHEN** the first `Estimated` response has sums that do not add up and the second (after feeding back the error) does add up
- **THEN** the service returns the second response with `200` and records `RecordContentRetry`

#### Scenario: A valid decline is not retried

- **WHEN** the response is a valid `OutOfScope`
- **THEN** the service returns it immediately without consuming retries

#### Scenario: Exhausted retries return 502

- **WHEN** after `MaxContentRetries` the `Estimated` result is still incoherent
- **THEN** the endpoint responds `502 code: incoherent` and the incoherent result is NOT written to the cache

### Requirement: User-facing status contract (code + status)

The system SHALL expose an explicit status to the user for each situation, through two discriminators. Error responses (4xx/5xx) MUST include a machine-readable `code` field in addition to the `error` message; the values MUST include `validation` (`400`), `moderation_flagged` / `prompt_injection` / `pii_detected` (`400`), `incoherent` (`502`) and `degraded` (`503`). `200` responses MUST expose `result.status` to distinguish a real estimate (`Estimated`) from a degradation (`OutOfScope` / `InsufficientInfo`). The frontend MUST select the UX according to `code` (rejection) or `status` (decline vs table), without parsing the message text.

#### Scenario: The error carries a stable code

- **WHEN** the endpoint responds with an error
- **THEN** the body is `{ "error": <message>, "code": <stable code> }` and the frontend chooses the message according to `code`

#### Scenario: The 200 distinguishes an estimate from a decline

- **WHEN** the endpoint responds `200`
- **THEN** the frontend renders the phases table if `result.status == Estimated`, or an explanatory card if it is `OutOfScope` / `InsufficientInfo`
