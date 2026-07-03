# CagDemo — Cache-Augmented Generation for Software Estimation

**Tag: v2.0-structured-input**

Proof-of-concept API that generates software project estimations using AI. A project manager describes a project (raw meeting notes or client requirements) plus a few typed options, and the system returns a **structured, typed estimate** — a summary, totals (duration, cost, confidence) and a breakdown into phases, each with its own duration, cost, confidence and assumptions.

The core technique is **Cache-Augmented Generation (CAG)**: a set of past estimation examples is injected directly into the LLM context window on every request (in `Cache/*.md`). This anchors the model's output to a consistent format and rate card, producing estimates that match the team's historical style — without fine-tuning or vector search.

The LLM is not treated as a free-text generator: the response is bound to a JSON Schema derived from the `EstimationResult` type (via MEAI structured output), so the model behaves like a function with a typed return value.

## Architecture

```
Client POSTs an EstimationRequest (JSON body):
  { description, projectType, detailLevel, outputFormat }
        │
        ▼
  CachedEstimationDecorator
    ├─ HIT  → return cached EstimationResult from Redis immediately
    └─ MISS → forward to ProviderFailoverPipeline
                  │
                  ▼
           ProviderFailoverPipeline
             ├─ Retry per provider (config-driven backoff)
             └─ Failover chain (config-driven): Gemini → OpenAI → Anthropic
                  │
                  ▼
           AiEstimationService
             ├─ ITemplateRenderer (Scriban)
             │   └─ Templates/v2/system.j2  (system prompt + cache context)
             │   └─ Templates/v2/user.j2    (user message + request)
             │   └─ Templates/v2/examples.j2 (few-shot examples)
             └─ IChatClient (MEAI) → GetResponseAsync<EstimationResult>
                  │
                  ▼
           Typed EstimationResult → wrapped in EstimationResponse (JSON)
```

## Pipeline Components

| Layer | Implementation | Responsibility |
|-------|---------------|----------------|
| Template engine | Scriban (`ITemplateRenderer`) | Renders versioned `.j2` prompt templates with conditional support |
| Prompt versioning | `Templates/{v1,v2}/` (`PromptVersion` in config) | Enables switching prompt versions at runtime |
| CAG context | `Cache/*.md` (static markdown examples) | Anchors LLM output to historical format and pricing |
| Structured output | MEAI `GetResponseAsync<EstimationResult>` | Binds the response to a JSON Schema derived from `EstimationResult` |
| Cache (L1 exact) | Redis via `ExactMatchCacheDecorator` | KV cache keyed by `sha256(request):sha256(context):modelFingerprint` |
| Cache (L2 semantic) | pgvector via `SemanticCacheDecorator` | Catches paraphrases/cross-lingual re-asks by embedding the description; optional, ships in shadow-mode |
| Model fingerprint | SHA256 of `provider\|model\|version\|templateContent` | Invalidates cache when prompt or model changes |
| Resiliency | Retry + failover chain | Retries per provider, falls through the configured provider chain |
| Telemetry | OpenTelemetry + Aspire Dashboard | Metrics, traces, logs |

**Visual:** the end-to-end pipeline, failure policies, and both caches → [`diagrams/estimation-pipeline.png`](diagrams/estimation-pipeline.png) (living diagram; source `.drawio`/`.md` alongside).

## LLM Providers

| Provider | Model | Cost (per 1M in/out) | Status |
|----------|-------|---------------------|--------|
| Google Gemini | gemini-2.5-flash | $0.30 / $2.50 | ✅ Primary |
| OpenAI | gpt-4o-mini | $0.15 / $0.60 | ✅ Secondary |
| Anthropic | claude-sonnet-4-6 | $3.00 / $15.00 | ⏸ Disabled |
| LmStudio | llama-3.2-3b-instruct | $0 / $0 (local) | ✅ Optional local |

The active failover order is config-driven (`Llm.Resilience` in `appsettings.json`); the default is Gemini → OpenAI → Anthropic.

## Prompt Templates (`Templates/v2/`)

### `system.j2`
System instructions with the CAG cache context injected via `{{ cacheContext }}`. Supports Scriban conditionals for adaptive prompting (e.g., by `projectType` / `detailLevel`).

### `user.j2`
User message wrapping the request `description`.

### `examples.j2`
Few-shot examples included in the system prompt.

## Endpoints

| Method | Path | Description |
|--------|------|-------------|
| POST | `/estimate` | Typed `EstimationRequest` body → `EstimationResponse` JSON (`result` + `metadata` + `promptVersion`) |
| GET | `/estimation-context` | System prompt + cache files for UI sidebar |
| GET | `/health` | Health check |

`/estimate` errors carry `{ error, code }`: `400` (`validation`, or `moderation_flagged`/`prompt_injection`/`pii_detected` from the input guardrail), `502` (`incoherent` — the LLM result failed coherence after retries), `503` (`degraded` — all providers unavailable). A `200` carries `result.status` (`Estimated`, or a graceful `OutOfScope`/`InsufficientInfo` decline). Full request/response contract → [`backend/src/CagDemo.Api/README.md`](backend/src/CagDemo.Api/README.md).

## Getting Started

```bash
# Infrastructure (Redis + Aspire Dashboard)
cd backend && docker compose up -d

# Backend API (http://localhost:5000)
cd backend && dotnet run --launch-profile http

# Frontend UI (http://localhost:3000)
cd ui && npm install && npm run dev
```

Or start everything at once with `./run.sh` (Docker + backend + frontend in the background;
`./run.sh stop` to tear down).

See `backend/src/CagDemo.Api/README.md` for the full backend contract and observability details.

## Testing

```bash
# Backend unit tests (xUnit)
cd backend && dotnet test tests/CagDemo.Tests/CagDemo.Tests.csproj

# End-to-end UI tests (Playwright) — brings up the stack, opens a browser, runs the suite
./run.sh test                 # matrix (deterministic) + @smoke (real stack/LLM)
./run.sh test --mocked-only   # matrix only — skips @smoke, needs no provider/API keys
```

The matrix tier mocks `/api/estimate` in the browser and deterministically covers every
two-channel state (all error codes, both declines, all output formats, the cache badge,
and form-validation edge cases); the `@smoke` tier runs one real happy path end-to-end.
Details → [`e2e/README.md`](e2e/README.md).

> **E2E gate:** changes touching `ui/`, the `/estimate` contract, or a guardrail must run
> `./run.sh test` before being archived in the OpenSpec flow (see `openspec/project.md`).

## License

MIT
