# CagDemo Backend

## What This Is

CagDemo is a proof-of-concept API that generates software project estimations using AI. A project manager pastes raw meeting notes or client requirements, and the system returns a structured cost and time estimate in Markdown — broken down by task, with hours, EUR cost, team composition, and timeline.

The core technique is **Cache-Augmented Generation (CAG)**: instead of sending the AI a blank prompt, we inject a set of past estimation examples directly into the context window. This anchors the model's output to a consistent format and rate card, producing estimates that match the team's historical style without fine-tuning.

---

## Business Flow

```
User pastes meeting notes
        ↓
Check Redis cache (is this exact request already answered?)
        ↓ MISS                          ↓ HIT
AI generates estimation          Return cached estimation instantly
(Gemini → OpenAI → Anthropic)
        ↓
Buffer response → store in Redis
        ↓
Stream response to browser in real-time (word by word)
```

**Why cache at the Redis level?** Estimation requests for the same project are often repeated (refreshing the page, multiple team members viewing). The Redis cache avoids redundant LLM calls with zero latency on repeated requests.

**Why stream (SSE)?** Large estimates take 5–15 seconds to generate. Streaming shows the result incrementally so the user sees progress instead of a blank screen.

---

## Architecture Overview

The backend uses **Vertical Slice Architecture (VSA)**: each feature owns its endpoint, request types, and business logic. Cross-cutting concerns (caching, resilience, observability) are layered via the Decorator pattern.

### Folder Structure

```
backend/
├── Features/
│   ├── Estimation/       ← GET /estimate  (main feature)
│   └── Context/          ← GET /estimation-context  (sidebar data)
├── Infrastructure/
│   ├── Ai/               ← MEAI wrappers for each LLM provider
│   ├── Cache/            ← LocalFileCacheService (reads Cache/*.md)
│   ├── Guardrails/       ← Redis KV cache decorator
│   ├── Resilience/       ← Multi-provider failover
│   └── Telemetry.cs      ← OpenTelemetry ActivitySource + Meters
├── Abstractions/         ← IEstimationService, ICacheService, IEndpoint,
│                            EstimationUpdate, CallMetadata
├── Extensions/           ← DI extension methods (LLM, guardrails, OTel)
├── Templates/
│   └── system_prompt.md  ← Prompt template ({cacheContext} replaced at runtime)
├── Cache/
│   └── *.md              ← Reference estimation examples (the "cache")
├── docker-compose.yml    ← Redis + Aspire Dashboard
└── appsettings.json
```

### Service Decorator Chain

```
IEstimationService (what endpoints see)
    └── CachedEstimationService       ← Redis KV cache + metrics
            └── ResilientEstimationService  ← Provider failover
                    ├── AiEstimationService("gemini")   ← primary
                    ├── AiEstimationService("openai")   ← secondary
                    └── AiEstimationService("anthropic") ← tertiary
```

Each layer is independent and replaceable. `EstimationEndpoint` only knows about `IEstimationService` — the decorator stack is assembled in DI at startup.

---

## SSE Streaming Protocol

### End-to-End Communication Flow

```
Browser (EventSource)
        │  GET /api/estimate?meetingSummary=...
        ▼
Next.js Route Handler   ui/app/api/estimate/route.ts
        │  validates input, proxies to GET http://localhost:5000/estimate?meetingSummary=...
        │  pipes upstream.body back to browser unchanged
        ▼
.NET Backend   Features/Estimation/EstimationEndpoint.cs
        │  Content-Type: text/event-stream
        │
        ├─ data: {"text":"..."}        × N   ← EstimationUpdate.Text chunks (flushed per chunk)
        ├─ event: metadata
        │  data: {"provider":...}      × 1   ← EstimationUpdate.Metadata (DurationMs enriched here)
        └─ event: done
           data: {}                    × 1   ← endpoint adds this after the async stream ends
        ▼
Next.js Route Handler
        │  streams chunks back to browser unchanged
        ▼
Browser EventSource listeners   ui/app/_components/EstimatorClient.tsx
        ├─ es.onmessage            → appends text chunk to output state
        ├─ "metadata" listener     → sets callMetadata state, records OTel metrics (input/output tokens, duration)
        ├─ "done" listener         → es.close(), sets status = "done"
        └─ "service-degraded"      → shows error banner, es.close(), sets status = "error"
```

**Why the Next.js proxy?** The browser cannot call `localhost:5000` directly in production — origins don't match. The Next.js route handler (`/api/estimate`) normalizes the origin and also adds input validation and a fallback error response if the backend is unreachable.

### Wire Format

```
data: {"text":"## Project Estimation\n"}      ← text chunk (N times)
data: {"text":"| Task | Hours | Cost |\n"}

event: metadata
data: {"provider":"gemini","model":"gemini-2.5-flash","inputTokens":2471,"outputTokens":426,"fromCache":false,"durationMs":3290}

event: done
data: {}
```

On cache hit, the full text arrives in one chunk followed immediately by metadata with `fromCache: true`.

On all-provider failure:
```
event: service-degraded
data: {"error":"All configured LLM providers failed."}
```

**Why JSON-encoded text chunks?** Markdown contains raw newlines. A bare `\n` inside an SSE `data:` field breaks the protocol. JSON escapes them safely.

---

## Key Technologies & Libraries

| Technology | Version | Role |
|---|---|---|
| **.NET 8 Minimal API** | 8.0 | HTTP server, DI container, routing |
| **Microsoft.Extensions.AI (MEAI)** | 10.7.0 | Provider-agnostic `IChatClient` abstraction over all LLMs |
| **Google.GenAI** | 1.8.0 | Gemini SDK with native MEAI adapter |
| **Anthropic SDK** | 12.29.0 | Claude SDK with MEAI adapter |
| **OpenAI SDK** | via MEAI | GPT models via MEAI wrapper |
| **Microsoft.Extensions.Caching.StackExchangeRedis** | 8.0.0 | `IDistributedCache` backed by Redis |
| **OpenTelemetry** | 1.11.x | Traces, metrics, logs exported via OTLP |
| **Aspire Dashboard** | 9.0 (Docker) | Local observability UI (traces + metrics + logs) |
| **Swashbuckle** | 6.9.0 | Swagger UI (dev only) |

### Why MEAI?

MEAI (`Microsoft.Extensions.AI`) is the key architectural decision for LLM integration. It provides a single `IChatClient` interface that all providers implement. Switching from Gemini to OpenAI to Anthropic requires **zero code changes** — only configuration. The `GetStreamingResponseAsync` API works identically across providers, including token usage reporting via `UsageContent`.

### Why CAG instead of RAG?

| | CAG (current) | RAG |
|---|---|---|
| Context injection | All examples in every prompt | Only relevant examples via vector search |
| Setup | Drop `.md` files in `Cache/` | Embedding pipeline + vector database |
| Best for | Small, curated example sets (<20 files) | Large document corpora |
| Cache invalidation | Model fingerprint hash | Re-embedding required |

The system is designed with `ICacheService` as the seam — replacing `LocalFileCacheService` with a vector-search implementation is the planned evolution to RAG.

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
ASPNETCORE_ENVIRONMENT=Development dotnet run
```

| URL | Purpose |
|---|---|
| `http://localhost:5000/estimate?meetingSummary=...` | Main SSE endpoint |
| `http://localhost:5000/estimation-context` | System prompt + cache files (for UI sidebar) |
| `http://localhost:5000/health` | Health check |
| `http://localhost:5000/swagger` | API documentation (dev only) |

> API keys go in `appsettings.Development.json` (git-ignored). Never commit them.

---

## Observability

Open `http://localhost:18888` after `docker compose up -d`.

### Custom Metrics

| Metric | Description |
|---|---|
| `cagdemo.cache.hits` | Requests served from Redis (no LLM call) |
| `cagdemo.cache.misses` | Requests that hit the LLM |
| `cagdemo.provider.failovers` | Provider failures, tagged by provider name |

### Cache Key Structure

Every Redis entry uses a 3-segment composite key:

```
estimation:{summaryHash}:{contextHash}:{modelFingerprint}
```

- **summaryHash** — SHA256 of the normalized meeting summary (lowercase, trimmed)
- **contextHash** — SHA256 of the full Cache/*.md content (invalidates when examples change)
- **modelFingerprint** — first 8 hex chars of SHA256(provider + model + system_prompt.md) — computed once at startup; changes when model or prompt template changes

This ensures stale cache entries are never served after a deployment that changes the model or prompt.

---

## Configuration Reference

```json
{
  "Llm": {
    "Gemini":    { "Enabled": true,  "ApiKey": "", "Model": "gemini-2.5-flash" },
    "OpenAI":    { "Enabled": true,  "ApiKey": "", "Model": "gpt-4o-mini" },
    "Anthropic": { "Enabled": false, "ApiKey": "", "Model": "claude-sonnet-4-6" },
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

## Adding a New LLM Provider

1. Add `PackageReference` in `CagDemo.csproj` and version in `Directory.Packages.props`
2. Add settings class or reuse `ProviderSettings`
3. Add a `ProviderSettings` property to `LlmSettings`
4. Add `Add{Provider}Provider()` in `Extensions/LlmExtensions.cs` — registers keyed `IEstimationService`
5. Add provider key to `ResilienceSettings` chain in `appsettings.json`

No other files change.

## Adding a New Endpoint

1. Create `Features/{Name}/{Name}Endpoint.cs` implementing `IEndpoint`
2. Done — the reflection scanner picks it up automatically

## Adding Knowledge to the Cache

Drop any `.md` file into `Cache/`. The `.csproj` copies it to the output directory. No code changes needed. The next request will produce a different `contextHash` and bypass the Redis cache.

---

## Planned Evolution: CAG → RAG

Replace `LocalFileCacheService` (reads all files) with a vector-search implementation that embeds documents and retrieves only the most semantically similar examples per request. `ICacheService` is the seam — no other layers change.
