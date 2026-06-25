# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

@.claude/docs/backend-standards.md
@.claude/docs/frontend-standards.md

---

## What This Project Does

**CagDemo** is a proof-of-concept API that generates software project estimations using AI. A project manager pastes raw meeting notes or client requirements, and the system returns a structured cost and time estimate in Markdown — broken down by task, with hours, EUR cost, team composition, and timeline.

The core technique is **Cache-Augmented Generation (CAG)**: a set of past estimation examples is injected directly into the LLM context window on every request (in `Cache/*.md`). This anchors the model's output to a consistent format and rate card, producing estimates that match the team's historical style — without fine-tuning or vector search.

**Business flow:**
```
User pastes meeting notes
        ↓
Check Redis (exact request already answered?)
        ↓ MISS                        ↓ HIT
AI generates a typed result   Return cached result instantly
(Gemini → OpenAI → Anthropic)
        ↓
Serialize EstimationResult → store in Redis
        ↓
Return EstimationResponse (result + metadata + promptVersion) as JSON
```

---

## Repository Structure

```
root/
├── backend/                            ← .NET 8 backend
│   ├── src/CagDemo.Api/                ← Minimal API (main code)
│   │   ├── Features/         ← VSA slices (one per use case)
│   │   │   ├── Estimation/   ← {Domain, Application, Infrastructure, Presentation}
│   │   │   ├── Context/      ← {Presentation}
│   │   │   └── Health/       ← {Presentation}
│   │   ├── Infrastructure/   ← cross-cutting: AI, cache, resilience, telemetry, templates
│   │   ├── Framework/        ← shared framework abstractions (IEndpoint)
│   │   ├── Extensions/       ← DI extension methods (endpoint scanner, observability)
│   │   ├── Cache/            ← *.md reference examples injected into every prompt
│   │   └── Templates/        ← Scriban templates for system prompt, user prompt, few-shots
│   ├── tests/CagDemo.Tests/            ← xUnit + NSubstitute tests
│   ├── Directory.Packages.props        ← Central NuGet package versions
│   └── docker-compose.yml              ← Redis + Aspire Dashboard
├── ui/                   ← Next.js 16 frontend
└── .claude/              ← Claude Code config (skills, commands, docs)
```

---

## Commands

```bash
# Dev Environment (Start/Stop everything)
./run.sh                                # Starts Docker, backend, and frontend UI in the background
./run.sh stop                           # Stops backend, frontend, and Docker infra cleanly

# Infrastructure (run manually)
cd backend && docker compose up -d      # starts Redis + Aspire Dashboard

# Backend
cd backend && dotnet build src/CagDemo.Api/CagDemo.csproj
cd backend && dotnet run --project src/CagDemo.Api/CagDemo.csproj
                                        # API at http://localhost:5000
                                        # Swagger at http://localhost:5000/swagger (dev only)
                                        # Observability UI at http://localhost:18888

# Tests
cd backend && dotnet test tests/CagDemo.Tests/CagDemo.Tests.csproj

# Frontend
cd ui && npm run dev                    # dev server at http://localhost:3000
cd ui && npm run build
```

---

## Key Design Decisions

### Why MEAI (Microsoft.Extensions.AI)?

`Microsoft.Extensions.AI` provides a single `IChatClient` interface that all LLM providers implement. Switching from Gemini to OpenAI to Anthropic requires **zero code changes** — only configuration. This is what enables the provider failover chain.

### Why VSA + Clean Architecture per slice?

The project combines **Vertical Slice Architecture** (organization by feature) with **Clean Architecture** (layers inside each feature). Each slice owns its full stack:

```
Features/Estimation/
  Domain/           ← pure business logic, no dependencies
  Application/      ← use case orchestration
  Infrastructure/   ← adapters to external systems (Redis cache, LLM providers)
  Presentation/     ← HTTP endpoint + DTOs
```

Dependencies flow inward: `Presentation → Application → Domain`. `Infrastructure` adapts external concerns.

### Why the Decorator Pattern for Services?

The `IEstimationService` decorator chain (Cache → Resilience → AI) separates concerns cleanly:
- `CachedEstimationDecorator` knows about Redis; nothing else does
- `ProviderFailoverPipeline` knows about failover; nothing else does
- `AiEstimationService` knows about LLMs; nothing else does

Each layer is independently testable and replaceable. `EstimationEndpoint` only sees `IEstimationService`.

**Important DI detail:** `ProviderFailoverPipeline` is registered as its **concrete type only** (not as `IEstimationService`). This avoids circular resolution when `GuardrailExtensions` resolves it to wrap it in `CachedEstimationDecorator`.

### Why a typed `EstimationResult` (structured output)?

The LLM is bound to a JSON Schema derived from `EstimationResult` via MEAI's `GetResponseAsync<EstimationResult>` (`useJsonSchemaResponseFormat: true`). The service returns a typed object — not free text — so callers get a guaranteed shape (summary, totals, phases). Per-call observability (provider, model, tokens, duration, cost, cache status) travels separately in `CallMetadata`, carried by `EstimationOutcome` internally and exposed to clients via `EstimationResponse.Metadata`.

### Why a single JSON response (not SSE/streaming)?

The endpoint returns the full typed `EstimationResult` in one `200 OK` JSON response (`POST /estimate`). Presentation (phases table, line items, narrative) is decided by the frontend from the typed result — the API never streams text or owns presentation.

### Why CAG before RAG?

For a small, curated set of examples (<20 files), injecting everything into every prompt is simpler and equally effective as vector search. The `ICacheService` interface is the seam for a future RAG swap — no other layers change.

---

## Non-Obvious Rules

- **All code and documentation must be in English.**
- **Always use `{}` for every conditional and loop body**, even single-line ones.
- **Postman collection** (`backend/src/CagDemo.Api/CagDemo.postman_collection.json`) must be kept in sync with the API — update it whenever an endpoint is added, modified, or removed.
- **Never set `Version` on a `<PackageReference>`** in the `.csproj` — `Directory.Packages.props` is the single source of truth.
- **API keys must never be committed** — use `appsettings.Development.json` (git-ignored) or environment variables.
- **Each slice owns its DI:** `Features/{Name}/DependencyInjection.cs` registers that slice's services. Cross-cutting concerns go in `Infrastructure/**/DependencyInjection.cs`.
- **Namespaces match folder paths:** `CagDemo.Features.{Name}.{Layer}` for slices, `CagDemo.Infrastructure.{Module}` for shared infra.

---

## API Endpoints

| Method | Path | Description |
|--------|------|-------------|
| POST | `/estimate` | Typed `EstimationRequest` JSON body → `EstimationResponse` JSON |
| GET | `/estimation-context` | JSON: `{ systemPrompt, cacheFiles: [{name, content}] }` for UI sidebar |
| GET | `/health` | Health check |
| GET | `/swagger` | Swagger UI (Development only) |

**`POST /estimate` request body:**
```json
{ "description": "...", "projectType": "WebSaaS", "detailLevel": "Medium", "outputFormat": "PhasesTable" }
```

**`200 OK` response body (`EstimationResponse`):**
```json
{
  "result": { "summary": "...", "totalDurationWeeks": 10, "totalCostEur": 12000, "confidencePct": 80, "phases": [ { "name": "Design", "durationWeeks": 4, "costEur": 4000, "confidencePct": 90, "assumptions": ["..."] } ] },
  "metadata": { "provider": "gemini", "model": "gemini-2.5-flash", "inputTokens": 2471, "outputTokens": 426, "fromCache": false, "durationMs": 3290, "finishReason": "stop", "costEstimateUsd": 0.0008 },
  "promptVersion": "v2"
}
```

Errors: `400` (invalid request), `500` (result failed business validation), `503` (all providers unavailable).

---

## Common AI Tasks — Quick Reference

### Add a new LLM provider
1. Add NuGet package to `src/CagDemo.Api/CagDemo.csproj` + version in `Directory.Packages.props`
2. Add `ProviderSettings` property to `Infrastructure/Ai/LlmSettings.cs` (with `PricePerMillionInputTokens` and `PricePerMillionOutputTokens`)
3. Add `Add{Provider}Provider()` in `Extensions/LlmExtensions.cs` — wrap the `IChatClient` with `.UseLogging().UseOpenTelemetry()` via `ChatClientBuilder`
4. Add pricing config under the provider in `appsettings.json`
5. Add provider key to `Llm.Resilience` order in `appsettings.json`

### Add a new API endpoint
1. Create `Features/{Name}/Presentation/{Name}Endpoint.cs` implementing `IEndpoint`
2. Create `Features/{Name}/DependencyInjection.cs` if the slice has services to register
3. Done — reflection scanner in `EndpointExtensions` picks it up automatically

### Add a cross-cutting concern (e.g., rate limiting)
1. Create a new class in `Features/Estimation/Infrastructure/` implementing `IEstimationService` as a decorator
2. Add it to the decorator chain in `Features/Estimation/DependencyInjection.cs`

### Add reference examples to the CAG context
Drop any `.md` file into `Cache/`. No code changes needed. The next request gets a different `contextHash` and bypasses Redis, so the new examples take effect immediately.

### Change the prompt template
Edit `Templates/v2/system.j2`. The `{cacheContext}` placeholder is replaced at runtime. No code changes needed. Changing the prompt changes `modelFingerprint`, so existing Redis entries are bypassed.

### Add a new custom metric
1. Add `Counter<long>` or `Histogram<long>` to `Infrastructure/Telemetry.cs` using the existing `_meter` field
2. Add the corresponding method to `Infrastructure/IMetricsRecorder.cs` and implement in `Infrastructure/MetricsRecorder.cs`
3. Instrument the call site by injecting `IMetricsRecorder` — never reference `Telemetry` statically outside `MetricsRecorder`

### Add input validation (FluentValidation)
1. Add a validator class in `Features/{Name}/Application/{Model}Validator.cs` extending `AbstractValidator<T>`
2. No DI registration needed — `Program.cs` auto-scans via `AddValidatorsFromAssemblyContaining<EstimationRequestValidator>()`
3. Inject `IValidator<T>` into the endpoint or application service
4. See `Features/Estimation/Application/EstimationRequestValidator.cs` for the pattern
5. Always preserve the exact error message format the front-end expects (use `.WithMessage()`)

---

## Infrastructure

```bash
cd backend && docker compose up -d
```

| Service | Port | Purpose |
|---------|------|---------|
| Redis | 6379 | KV cache for estimation responses |
| Aspire Dashboard UI | 18888 | Traces, metrics, logs |
| Aspire OTLP | 18889 | Telemetry ingestion endpoint |
