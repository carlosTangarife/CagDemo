# CagDemo — Estimation Pipeline (steps · failure policies · caches)

The `POST /estimate` request flow: input guardrails, the two-layer response cache
(L1 exact / L2 semantic), the LLM call with content-retry, the output guardrail, and
cache write. Colors mark the three failure policies — red = **exception** (abort),
amber = **fix·retry**, green = **filter** (graceful degrade); blue = **cache** layers.

```mermaid
flowchart LR
    REQ(["POST /estimate"]) --> VAL{"Request valid?"}
    VAL -->|no| E400V["400 validation"]
    VAL -->|yes| MOD{"Input moderation"}

    MOD -->|"flagged (EXCEPTION)"| E400M["400 injection / PII / flagged"]
    MOD -->|ok| L1{"L1 exact-match (Redis hash)"}

    L1 -->|hit| OKE(["200 · CacheKind.Exact"])
    L1 -->|miss| L2{"L2 semantic (pgvector KNN)"}

    L2 -->|"hit >= threshold & enforce"| OKS(["200 · CacheKind.Semantic + score"])
    L2 -->|"miss / shadow / below threshold"| RENDER["Render prompt (Scriban)"]
    L2 -.->|"embedding or pg fails: fail-open"| RENDER

    RENDER --> LLM[["LLM call + content-retry"]]
    LLM -->|"all providers down"| E503["503 degraded"]
    LLM --> OUT{"Output guardrail (coherence + status)"}

    OUT -->|"incoherent after retries (FIX·RETRY)"| E502["502 incoherent"]
    OUT -->|"OutOfScope / InsufficientInfo / low-confidence (FILTER)"| DECLINE(["200 · graceful decline"])
    OUT -->|"Estimated (confident)"| WRITE["Cache write (L1 valid; L2 only if Estimated)"]

    WRITE --> OKN(["200 · CacheKind.None"])

    classDef exception fill:#f8d7da,stroke:#b02a37,color:#3d0a12;
    classDef fixretry fill:#fde8c8,stroke:#b8860b,color:#3d2c05;
    classDef filter fill:#d1e7dd,stroke:#146c43,color:#052b18;
    classDef cache fill:#dbeafe,stroke:#1d4ed8,color:#0a1f52;

    class MOD,E400M,E400V exception;
    class LLM,E502,E503 fixretry;
    class OUT,DECLINE filter;
    class L1,L2,WRITE,OKE,OKS cache;
```

## Nodes

| id | label | type | notes |
|----|-------|------|-------|
| REQ | POST /estimate | start | Typed `EstimationRequest` JSON body |
| VAL | Request valid? | decision | `EstimationRequestValidator` (FluentValidation) |
| E400V | 400 validation | end | `code: validation` |
| MOD | Input moderation | decision | `IInputModerator` — regex injection patterns + PII regex + Moderation API; runs **before** the cache; **EXCEPTION** policy |
| E400M | 400 injection / PII / flagged | end | `code: moderation_flagged \| prompt_injection \| pii_detected` |
| L1 | L1 exact-match (Redis hash) | decision | Key `SHA256(request):SHA256(ctx):modelFingerprint`; hit ⇒ no embedding, no LLM |
| OKE | 200 · CacheKind.Exact | end | Served from Redis |
| L2 | L2 semantic (pgvector KNN) | decision | Embed description → bucketed nearest neighbor; **shadow-mode** logs+writes but never bypasses; **fail-open** on embedding/pg failure |
| OKS | 200 · CacheKind.Semantic + score | end | Served neighbor; `SimilarityScore` in metadata |
| RENDER | Render prompt (Scriban) | process | Deterministic template render; the system prompt (v4) marks `<project_description>` as **untrusted** input (prompt-level anti-injection) |
| LLM | LLM call + content-retry | subprocess | `AiEstimationService` inside `ProviderFailoverPipeline`; **FIX·RETRY** on business incoherence |
| E503 | 503 degraded | end | `ServiceDegradedException` — all providers exhausted |
| OUT | Output guardrail (coherence + status) | decision | `EstimationResultValidator` (status-aware) + `ScopeResponseFilter` (low-confidence `Estimated` → `InsufficientInfo`, never throws) |
| E502 | 502 incoherent | end | `IncoherentEstimationException` after `MaxContentRetries`; propagates without failover |
| DECLINE | 200 · graceful decline | end | `OutOfScope` / `InsufficientInfo` (incl. low-confidence filtered) — **FILTER**, not an error |
| WRITE | Cache write (L1 valid; L2 only if Estimated) | process | L2 skips declines (a rephrase must not inherit a decline) |
| OKN | 200 · CacheKind.None | end | Fresh LLM result; written to both caches |

## Edges

| from | to | condition |
|------|----|-----------|
| REQ | VAL | — |
| VAL | E400V | invalid request |
| VAL | MOD | valid |
| MOD | E400M | flagged (exception) |
| MOD | L1 | ok |
| L1 | OKE | exact hit |
| L1 | L2 | exact miss |
| L2 | OKS | hit ≥ threshold AND enforce mode |
| L2 | RENDER | miss / shadow-mode / below threshold |
| L2 | RENDER | embedding or pgvector failure (fail-open, dashed) |
| RENDER | LLM | — |
| LLM | E503 | all providers down |
| LLM | OUT | model responded |
| OUT | E502 | incoherent after content retries (fix·retry) |
| OUT | DECLINE | OutOfScope / InsufficientInfo (filter) |
| OUT | WRITE | Estimated |
| WRITE | OKN | — |

## Failure policies (as in the course slide)

| Policy | Trigger | Result |
|--------|---------|--------|
| **EXCEPTION · abort** | prompt injection / PII / moderation flag | `400 {code}` — request never reaches the LLM or cache |
| **FIX·RETRY · retry** | phase sums don't match totals / missing field | re-ask model up to `MaxContentRetries`; exhaust ⇒ `502 incoherent` |
| **FILTER · degrade** | not a software project / too vague / **low-confidence estimate** | `200` with `OutOfScope` / `InsufficientInfo` (calm decline; low-confidence via `ScopeResponseFilter`) |
| *(not a guardrail)* semantic cache | embedding or pgvector unavailable | **fail-open** → proceed to LLM; **shadow-mode** never bypasses until calibrated |

## Source

- `backend/src/CagDemo.Api/Features/Estimation/Presentation/EstimationEndpoint.cs:34` (request validation), `:44` (moderation before handler), `:58` (502 incoherent), `:63` (503 degraded)
- `backend/src/CagDemo.Api/Infrastructure/Moderation/InputModerator.cs:43` (ValidateAsync — regex injection patterns), `:89` (Handle — exception/shadow policy)
- `backend/src/CagDemo.Api/Features/Estimation/Application/ScopeResponseFilter.cs` (low-confidence output FILTER → InsufficientInfo)
- `backend/src/CagDemo.Api/Templates/v4/system.j2` (`<security>` — treats `<project_description>` as untrusted; prompt-level anti-injection)
- `backend/src/CagDemo.Api/Features/Estimation/Infrastructure/ExactMatchCacheDecorator.cs:45` (hit), `:95` (BuildKey)
- `backend/src/CagDemo.Api/Features/Estimation/Infrastructure/SemanticCacheDecorator.cs:51` (embed), `:63` (bucketed lookup), `:72` (shadow/enforce gate), `:110` (write only if Estimated)
- `backend/src/CagDemo.Api/Features/Estimation/Infrastructure/ProviderFailoverPipeline.cs:65` (failover loop), `:79` (ServiceDegradedException)
- `backend/src/CagDemo.Api/Features/Estimation/Application/AiEstimationService.cs:66` (content-retry loop), `:82` (IncoherentEstimationException)
- `backend/src/CagDemo.Api/Features/Estimation/Application/EstimationResultValidator.cs` (status-aware coherence rules — FILTER)
