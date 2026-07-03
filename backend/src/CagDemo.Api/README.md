# CagDemo Backend

## What This Is

CagDemo is a proof-of-concept API that generates software project estimations using AI. A project manager describes a project (raw meeting notes or client requirements) plus a few typed options, and the system returns a **structured, typed estimate** — a summary, totals (duration, cost, confidence) and a breakdown into phases, each with its own duration, cost, confidence and assumptions.

The core technique is **Cache-Augmented Generation (CAG)**: instead of sending the AI a blank prompt, we inject a set of past estimation examples directly into the context window. This anchors the model's output to a consistent format and rate card, producing estimates that match the team's historical style without fine-tuning.

The LLM is not treated as a free-text generator: the response is bound to a JSON Schema derived from the `EstimationResult` type, so the model behaves like a function with a typed return value.

---

## Business Flow

```
User submits an EstimationRequest (description + projectType + detailLevel + outputFormat)
        ↓
Check Redis cache (is this exact request + context + model already answered?)
        ↓ MISS                          ↓ HIT
AI generates a typed EstimationResult   Return cached EstimationResult instantly
(Gemini → OpenAI → Anthropic failover)
        ↓
Serialize result → store in Redis
        ↓
Return EstimationResponse (result + metadata + promptVersion) as JSON
```

**Why cache at the Redis level?** Estimation requests for the same project are often repeated (refreshing the page, multiple team members viewing). The Redis cache avoids redundant LLM calls with near-zero latency on repeated requests.

**Why a single JSON response (not streaming)?** The endpoint returns the full typed `EstimationResult` in one `200 OK` response. The frontend decides how to present it (phases table, line items, narrative) — presentation never lives in the API.

---

## Architecture Overview

The backend uses **Vertical Slice Architecture (VSA)**: each feature owns its endpoint, request types, and business logic, organized into Clean Architecture layers (`Domain → Application → Infrastructure → Presentation`). Cross-cutting concerns (caching, resilience, observability) are layered via the Decorator pattern.

### Folder Structure

```
backend/src/CagDemo.Api/
├── Features/
│   ├── Estimation/                 ← POST /estimate  (main feature)
│   │   ├── Domain/                 ← EstimationRequest/Result/Response/Outcome,
│   │   │                             CallMetadata, IEstimationService, exceptions
│   │   ├── Application/            ← AiEstimationService, EstimationHandler, validators, PricingService
│   │   ├── Infrastructure/        ← ExactMatchCacheDecorator, SemanticCacheDecorator, PgVectorSemanticCacheStore, ProviderFailoverPipeline, ModelFingerprint
│   │   ├── Presentation/          ← EstimationEndpoint
│   │   └── DependencyInjection.cs ← AddEstimationFeature (slice DI: providers + pipeline + cache decorator)
│   ├── Context/                    ← GET /estimation-context  (sidebar data)
│   └── Health/                     ← GET /health
├── Infrastructure/
│   ├── Ai/                         ← LLM settings, provider config
│   ├── Cache/                      ← LocalFileCacheService (reads Cache/*.md), Redis settings
│   ├── Resilience/                 ← error classification + backoff strategies
│   ├── Templates/                  ← Scriban template renderer
│   ├── Telemetry.cs                ← OpenTelemetry ActivitySource + metric instruments
│   ├── MetricsRecorder.cs          ← the only type that touches Telemetry.* instruments
│   └── DependencyInjection.cs      ← AddSharedInfrastructure (metrics, cache reader, renderer)
├── Framework/                      ← IEndpoint (reflection-scanned)
├── Extensions/                     ← DI extension methods (OTel, endpoint scanner)
├── Templates/
│   ├── v1../v4/{system,user,examples}.j2  ← Scriban prompt templates (v4 active)
│   └── v2/{system,user,examples}.j2
├── Cache/
│   └── *.md                        ← Reference estimation examples (the CAG "cache")
├── docker-compose.yml              ← Redis + Aspire Dashboard
└── appsettings.json
```

### Service Decorator Chain

```
IEstimationService (what endpoints see)
    └── ExactMatchCacheDecorator          ← L1: Redis KV cache (exact hash) + hit/miss metrics
            └── SemanticCacheDecorator    ← L2: OpenAI embedding + pgvector KNN (optional; shadow-mode by default)
                    └── ProviderFailoverPipeline  ← ordered provider failover + retry/backoff
                            ├── AiEstimationService("gemini")    ← primary
                            ├── AiEstimationService("openai")    ← secondary
                            └── AiEstimationService("anthropic") ← tertiary
```

Ordered cheapest-first: the exact hash lookup (L1) runs before the embedding call (L2), which runs before the LLM. On a full miss, both caches write. The semantic layer is present only when `SemanticCache.Enabled` is true and an OpenAI key exists; otherwise the chain is L1 → pipeline. Each layer is independent and replaceable. `EstimationEndpoint` only knows about `IEstimationService` — the decorator stack is assembled in the Estimation slice DI at startup (`Features/Estimation/DependencyInjection.cs` → `AddEstimationFeature` wraps `ProviderFailoverPipeline` in `SemanticCacheDecorator` (optional) and then `ExactMatchCacheDecorator`).

The semantic cache serves a neighbor only when its cosine similarity (`1 - distance`, surfaced as `CallMetadata.SimilarityScore`) is ≥ `SimilarityThreshold`; ships in shadow mode (computes + logs + writes, never bypasses the LLM) until calibrated. Only `Status == Estimated` results are written to L2.

> The illustrative chain above lists `gemini → openai → anthropic`; the **active** order is config-driven (`Llm.Resilience` in `appsettings.json`).

### Pipeline & failure policies (living diagram)

The full `/estimate` flow — the 6 steps, the two response caches (L1 exact / L2 semantic), and the three guardrail failure policies (red = **exception/abort**, amber = **fix·retry**, green = **filter/graceful decline**):

![CagDemo estimation pipeline — steps, failure policies, and the L1/L2 caches](../../../diagrams/estimation-pipeline.png)

> Living diagram — editable source `diagrams/estimation-pipeline.drawio`; Mermaid + node/edge tables with `file:line` refs in `diagrams/estimation-pipeline.md`. Regenerate after pipeline changes with the `diagram-export` skill (`node .claude/skills/diagram-export/scripts/render.cjs diagrams/estimation-pipeline.md diagrams/estimation-pipeline.png`).

---

## Request / Response Contract

`/estimate` is a **`POST`** that receives the `EstimationRequest` in the **JSON body** and returns a typed `EstimationResponse`:

```
Browser
        │  POST /api/estimate   (JSON body)
        ▼
Next.js Route Handler   ui/app/api/estimate/route.ts
        │  proxies to POST http://localhost:5000/estimate, returns the JSON unchanged
        │  (normalizes origin for production + 502 fallback if the backend is unreachable)
        ▼
.NET Backend   Features/Estimation/Presentation/EstimationEndpoint.cs
        │  validates request (FluentValidation) → delegates to EstimationHandler (Application)
        │  EstimationHandler: loads cache context → IEstimationService → validates result
        │    coherence → enriches metadata (duration + cost) → records metrics
        │  endpoint maps outcomes to HTTP: 200 / 400 / 502 (incoherent) / 503 (all providers down)
        ▼
Browser   ui/app/_components/EstimatorClient.tsx
        │  await fetch(...).json()  → renders result.phases / result.summary
        ▼
```

### Request body

```json
{
  "description": "Build a customer portal with SSO and billing",
  "projectType": "WebSaaS",
  "detailLevel": "Medium",
  "outputFormat": "PhasesTable"
}
```

Enums (`projectType`, `detailLevel`, `outputFormat`) are accepted as strings (e.g. `"WebSaaS"`). `outputFormat` is only a hint to the prompt — it never changes the shape of the returned `EstimationResult`.

### Response body

```json
{
  "result": {
    "status": "Estimated",
    "summary": "## Project Estimation ...",
    "totalDurationWeeks": 10,
    "totalCostEur": 12000,
    "confidencePct": 80,
    "phases": [
      { "name": "Design", "durationWeeks": 4, "costEur": 4000, "confidencePct": 90, "assumptions": ["..."] }
    ]
  },
  "metadata": {
    "provider": "gemini", "model": "gemini-2.5-flash",
    "inputTokens": 2471, "outputTokens": 426,
    "fromCache": false, "durationMs": 3290,
    "finishReason": "stop", "costEstimateUsd": 0.0008
  },
  "promptVersion": "v4"
}
```

On a cache hit, `metadata.fromCache` is `true` and `provider`/`model` report `"cache"`/`"redis"`.

**`result.status` discriminates the outcome** (Layer 5 + prompt robustness):
- `Estimated` — a real estimate, with phases and non-zero totals (rules above apply).
- `OutOfScope` — the request is not a software project; declined gracefully with empty `phases`, zero totals, and an explanatory `summary`. Still a `200`.
- `InsufficientInfo` — software but too vague to estimate; declined gracefully the same way.

**Error responses** share the shape `{ "error": "...", "code": "..." }` so the frontend branches on a stable `code`:

| Status | `code` | Cause |
|---|---|---|
| `400` | `validation` | Request fails `EstimationRequestValidator` |
| `400` | `moderation_flagged` / `prompt_injection` / `pii_detected` | Input guardrail (`IInputModerator`, Layer 2) tripped in enforcing mode |
| `502` | `incoherent` | The LLM could not return a coherent result after content retries (`IncoherentEstimationException`) — *Bad Gateway* because the bad data came from upstream |
| `503` | `degraded` | All providers exhausted (`ServiceDegradedException`) |

**Guardrail pipeline (defense in depth):** input moderation runs *before* the cache lookup (an unsafe input never gets a fast cached answer). Its prompt-injection detection is **regex-based** (whitespace-robust; catches `ignore … instructions`, `forget everything`, `new instructions:`, role-hijacks, and stray `<system>`/`</project_description>` tags), alongside PII regex and the OpenAI Moderation API. Output business-validation runs *inside* `AiEstimationService` with a content-retry loop (re-ask the model with the validation error appended, up to `MaxContentRetries`), followed by a low-confidence **filter** (`ScopeResponseFilter`) that re-classifies a low-confidence `Estimated` as an `InsufficientInfo` decline (never throws) — so only valid, filtered results are ever cached. Content retries are distinct from the transport retries in `ProviderFailoverPipeline`. There is also a **prompt-level** defense: the `v4` system prompt (`Templates/v4/system.j2`) contains a `<security>` block instructing the model to treat everything inside `<project_description>` as untrusted input it must never obey — belt-and-suspenders with the regex input guardrail. A coherent-but-hallucinated result that sums correctly is **not** caught — that needs LLM-as-judge (not yet implemented).

---

## Key Technologies & Libraries

| Technology | Version | Role |
|---|---|---|
| **.NET 8 Minimal API** | 8.0 | HTTP server, DI container, routing |
| **Microsoft.Extensions.AI (MEAI)** | 10.7.0 | Provider-agnostic `IChatClient` abstraction over all LLMs |
| **Google.GenAI** | 1.8.0 | Gemini SDK with native MEAI adapter |
| **Anthropic SDK** | 12.29.0 | Claude SDK with MEAI adapter |
| **OpenAI SDK** | via MEAI | GPT models via MEAI wrapper |
| **Scriban** | — | `.j2` prompt template rendering (`Templates/v1`–`v4`; `v4` active — adds the `<security>` anti-injection block) |
| **FluentValidation** | — | Request and status-aware result coherence validation |
| **Microsoft.Extensions.Caching.StackExchangeRedis** | 8.0.0 | `IDistributedCache` backed by Redis |
| **OpenTelemetry** | 1.11.x | Traces, metrics, logs exported via OTLP |
| **Aspire Dashboard** | 9.0 (Docker) | Local observability UI (traces + metrics + logs) |
| **Swashbuckle** | 6.9.0 | Swagger UI (dev only) |

### Why MEAI?

MEAI (`Microsoft.Extensions.AI`) is the key architectural decision for LLM integration. It provides a single `IChatClient` interface that all providers implement. Switching from Gemini to OpenAI to Anthropic requires **zero code changes** — only configuration. The `GetResponseAsync<EstimationResult>` API (with `useJsonSchemaResponseFormat: true`) works identically across providers: MEAI derives the JSON Schema from `EstimationResult`, attaches it with each provider's native mechanism (Structured Outputs on OpenAI, forced tool-use on Anthropic, JSON-via-prompt fallback elsewhere), retries on schema mismatch, and reports token usage via `UsageContent`.

### Why CAG instead of RAG?

| | CAG (current) | RAG |
|---|---|---|
| Context injection | All examples in every prompt | Only relevant examples via vector search |
| Setup | Drop `.md` files in `Cache/` | Embedding pipeline + vector database |
| Best for | Small, curated example sets (<20 files) | Large document corpora |
| Cache invalidation | Model fingerprint hash | Re-embedding required |

The system is designed with `ICacheService` as the seam — replacing `LocalFileCacheService` with a vector-search implementation is the planned evolution to RAG.

> **Distinct "caches" in this system** — don't confuse them: `ICacheService` / `LocalFileCacheService` reads the CAG **context** (`Cache/*.md`) injected into every prompt, while the **response** caches store the **LLM result** — `IDistributedCache` (Redis, behind `ExactMatchCacheDecorator`) keyed by exact request + context + model fingerprint (L1), and pgvector (behind `SemanticCacheDecorator`) keyed by the deterministic bucket + description embedding (L2).

---

## Infrastructure

All infrastructure services run via Docker Compose:

```bash
cd backend
docker compose up -d
```

| Service | Port | Purpose |
|---|---|---|
| Redis | 6379 | KV cache for estimation responses |
| Aspire Dashboard UI | 18888 | Observability: traces, metrics, logs |
| Aspire OTLP | 18889 | Telemetry ingestion endpoint |

---

## Running the API

```bash
cd backend
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/CagDemo.Api/CagDemo.csproj
```

| URL | Method | Purpose |
|---|---|---|
| `http://localhost:5000/estimate` | POST | Main endpoint — typed `EstimationRequest` body → `EstimationResponse` JSON |
| `http://localhost:5000/estimation-context` | GET | System prompt + cache files (for UI sidebar) |
| `http://localhost:5000/health` | GET | Health check |
| `http://localhost:5000/swagger` | GET | API documentation (dev only) |

> API keys go in `appsettings.Development.json` (git-ignored). Never commit them.

---

## Observability

Open `http://localhost:18888` after `docker compose up -d`.

### Custom Metrics

All custom metrics are emitted through `IMetricsRecorder` (`MetricsRecorder` is the only type that
touches the `Telemetry.*` instruments). Defined in `Infrastructure/Telemetry.cs`:

| Metric | Description |
|---|---|
| `cagdemo.cache.hits` / `cagdemo.cache.misses` | Requests served from Redis vs. requests that hit the LLM |
| `cagdemo.provider.failovers` | Provider failures, tagged by provider |
| `cagdemo.provider.fallbacks` | Fallback attempts, tagged `from_provider` → `to_provider` |
| `cagdemo.llm.retries` | Rate-limit/timeout retries, tagged by provider + attempt |
| `cagdemo.llm.errors` | LLM errors, tagged by provider + `error_type` (auth / rate_limit / timeout / server_error) |
| `cagdemo.llm.input_tokens` / `cagdemo.llm.output_tokens` | Tokens per call |
| `cagdemo.llm.duration_ms` / `cagdemo.llm.cost_usd` | Latency + estimated cost per call |
| `cagdemo.llm.finish_reasons` | Distribution of finish reasons |

### Cache Key Structure

Every Redis entry uses a 3-segment composite key:

```
estimation:{requestHash}:{contextHash}:{modelFingerprint}
```

- **requestHash** — SHA256 of the normalized request (`ExactMatchCacheDecorator.SerializeRequest`)
- **contextHash** — SHA256 of the full `Cache/*.md` content (invalidates when examples change)
- **modelFingerprint** — first 8 hex chars of SHA256(provider + model + prompt version + `system.j2` + `user.j2` + `examples.j2`) via `ModelFingerprint.Compute`, read from `ContentRootPath` (the same template copy the renderer renders); the model resolves cloud providers and LmStudio entries (by name). Computed once at startup; changes when the model or any prompt template changes

This ensures stale cache entries are never served after a deployment that changes the model or prompt.

---

## Configuration Reference

```json
{
  "Llm": {
    "Gemini":    { "Enabled": true,  "ApiKey": "", "Model": "gemini-2.5-flash" },
    "OpenAI":    { "Enabled": true,  "ApiKey": "", "Model": "gpt-4o-mini" },
    "Anthropic": { "Enabled": false, "ApiKey": "", "Model": "claude-sonnet-4-6" },
    "PromptVersion": "v4",
    "Resilience": {
      "PrimaryProvider":   "gemini",
      "SecondaryProvider": "openai",
      "TertiaryProvider":  "anthropic"
    }
  },
  "Redis": {
    "ConnectionString": "localhost:6379",
    "TtlSeconds": 3600
  },
  "Observability": {
    "OtlpEndpoint": "http://localhost:18889"
  }
}
```

---

## Extending the Backend

Step-by-step "how to add X" recipes (new provider, endpoint, decorator, metric, validator, prompt
template, CAG example) are the canonical agent/developer reference and live in
[`.claude/docs/backend-standards.md`](../../../.claude/docs/backend-standards.md) → *Adding New Code*.
In short: a new provider is an `Add{Provider}Provider()` in `Features/Estimation/DependencyInjection.cs`
delegating to the shared `BuildService`; a new endpoint is a `Features/{Name}/Presentation/{Name}Endpoint.cs`
implementing `IEndpoint` (auto-discovered); a new CAG example is just a `.md` dropped into `Cache/`.

---

## Planned Evolution: CAG → RAG

Replace `LocalFileCacheService` (reads all files) with a vector-search implementation that embeds documents and retrieves only the most semantically similar examples per request. `ICacheService` is the seam — no other layers change.
