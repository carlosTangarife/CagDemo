# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

@.claude/docs/backend-standards.md
@.claude/docs/frontend-standards.md

---

## What This Project Does

**CagDemo** is a proof-of-concept API that turns raw project notes into a structured, typed cost/time estimate. The core technique is **Cache-Augmented Generation (CAG)**: curated past examples (`Cache/*.md`) are injected into the LLM context on every request to anchor the output's format and rate card — no fine-tuning, no vector search.

> **Full overview** → [`README.md`](README.md). **Backend architecture, contract & observability (the deep reference)** → [`backend/src/CagDemo.Api/README.md`](backend/src/CagDemo.Api/README.md).

---

## Repository Structure

```
backend/    ← .NET 8 Minimal API (VSA + Clean Architecture per slice)
ui/         ← Next.js 16 frontend
.claude/    ← Claude Code config (skills, commands, docs)
openspec/   ← OpenSpec change proposals
```

Full backend folder layout → backend README *Folder Structure*.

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
cd backend && dotnet test tests/CagDemo.Tests/CagDemo.Tests.csproj    # backend unit tests (xUnit)
./run.sh test                           # E2E (Playwright): starts stack, runs matrix + @smoke
./run.sh test --mocked-only             # E2E matrix only (no LLM/provider needed)

# Frontend
cd ui && npm run dev                    # dev server at http://localhost:3000
cd ui && npm run build
```

---

## Key Design Decisions

One line each — full rationale lives in the backend README (*Why MEAI* / *Why CAG instead of RAG*):

- **MEAI (`IChatClient`)** — one interface for every provider; switching is config-only (enables the failover chain).
- **VSA + Clean Architecture per slice** — each feature owns `Domain → Application → Infrastructure → Presentation`; dependencies flow inward.
- **Decorator chain** — `ExactMatchCacheDecorator → SemanticCacheDecorator → ProviderFailoverPipeline → AiEstimationService`, each a single concern behind `IEstimationService`. L1 (exact hash, Redis) runs before L2 (semantic: OpenAI embedding + pgvector KNN); L2 is optional (`SemanticCache.Enabled` + OpenAI key) and ships in shadow-mode.
- **Typed `EstimationResult`** — bound to a JSON Schema via MEAI structured output; per-call observability rides separately in `CallMetadata`.
- **Single JSON response (no SSE)** — the endpoint returns the full typed result; the frontend owns presentation.
- **CAG before RAG** — `ICacheService` is the seam for a future vector-search swap; no other layer changes.

**Important DI detail:** `ProviderFailoverPipeline` is registered as its **concrete type only** (not as `IEstimationService`), avoiding circular resolution when the Estimation slice DI (`Features/Estimation/DependencyInjection.cs` → `AddEstimationFeature`) wraps it in `SemanticCacheDecorator` (optional) and `ExactMatchCacheDecorator`.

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

Every error response carries `{ error, code }` (stable `code` discriminator). Errors: `400` `code: validation` (invalid request) / `code: moderation_flagged|prompt_injection|pii_detected` (input guardrail), `502` `code: incoherent` (the LLM returned an incoherent result after content retries), `503` `code: degraded` (all providers unavailable).

A `200` carries `result.status` ∈ `Estimated | OutOfScope | InsufficientInfo`. The last two are **graceful declines** (empty phases, zero totals, explanatory summary) — not errors. Guardrails: input moderation (`IInputModerator`) runs **before** the cache; output validation runs **inside** `AiEstimationService` with a content-retry loop, so only valid results are cached. Coherent hallucinations are not yet caught (needs LLM-as-judge).

Full request/response JSON contract → backend README *Request / Response Contract*.

---

## Common Tasks

Step-by-step recipes — add a provider / endpoint / decorator / metric / validator / prompt template / CAG example — live in `.claude/docs/backend-standards.md` → *Adding New Code* (auto-loaded via the `@import` at the top of this file). Frontend recipes → `.claude/docs/frontend-standards.md`.

---

## Architecture Map (pointers)

| Need | Doc |
|------|-----|
| Project overview + getting started | `README.md` |
| Backend deep reference — architecture, request/response contract, observability, cache key + fingerprint, infra & ports | `backend/src/CagDemo.Api/README.md` |
| Backend conventions + how-to recipes | `.claude/docs/backend-standards.md` |
| Frontend conventions + React 19 / Next.js 16 patterns | `.claude/docs/frontend-standards.md` |

Infrastructure quick ref: `cd backend && docker compose up -d` → Redis `6379`, Aspire Dashboard `18888`, OTLP `18889` (details in the backend README *Infrastructure*).
