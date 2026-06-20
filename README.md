# CagDemo — Cache-Augmented Generation for Software Estimation

**Tag: v1.0-single-input**

Proof-of-concept API that generates software project estimations using AI. A project manager pastes raw meeting notes or client requirements, and the system returns a structured cost and time estimate in Markdown — broken down by task, with hours, EUR cost, team composition, and timeline.

The core technique is **Cache-Augmented Generation (CAG)**: a set of past estimation examples is injected directly into the LLM context window on every request (in `Cache/*.md`). This anchors the model's output to a consistent format and rate card, producing estimates that match the team's historical style — without fine-tuning or vector search.

## Architecture

```
User pastes meeting summary via ?meetingSummary= query param
        │
        ▼
  CachedEstimationService
    ├─ HIT  → return cached response from Redis immediately
    └─ MISS → forward to ResilientEstimationService
                  │
                  ▼
           ResilientEstimationService
             ├─ Retry per provider (3 attempts)
             └─ Failover chain: LmStudio → Gemini → OpenAI → Anthropic
                  │
                  ▼
           AiEstimationService
             ├─ ITemplateRenderer (Scriban)
             │   └─ Templates/v1/system.j2 (system prompt + cache context)
             │   └─ Templates/v1/user.j2  (user message + meeting summary)
             └─ IChatClient (MEAI) → LLM provider
                  │
                  ▼
           SSE stream: text chunks → metadata → done
```

## Pipeline Components

| Layer | Implementation | Responsibility |
|-------|---------------|----------------|
| Template engine | Scriban 7.2.4 (`ITemplateRenderer`) | Renders versioned `.j2` prompt templates with conditional support |
| Prompt versioning | `Templates/v1/` directory (`PromptVersion` in config) | Enables switching prompt versions at runtime |
| CAG context | `Cache/*.md` (static markdown examples) | Anchors LLM output to historical format and pricing |
| Cache | Redis via `CachedEstimationService` | KV cache keyed by `sha256(summary):sha256(context):modelFingerprint` |
| Model fingerprint | SHA256 of `provider|model|version|templateContent` | Invalidates cache when prompt or model changes |
| Resiliency | Retry + failover chain | Retries per provider (3×), falls through providers |
| Telemetry | OpenTelemetry + Aspire Dashboard | 11 metrics, traces, logs |
| SSE | `SseWriter` | Streams `{text}`, `{metadata}`, `{done}`, `{service-degraded}` events |

## LLM Providers

| Provider | Model | Cost (per 1M in/out) | Status |
|----------|-------|---------------------|--------|
| Google Gemini | gemini-2.5-flash | $0.30 / $2.50 | ✅ Primary |
| OpenAI | gpt-4o-mini | $0.15 / $0.60 | ✅ Secondary |
| Anthropic | claude-sonnet-4-6 | $3.00 / $15.00 | ⏸ Disabled |
| LmStudio | llama-3.2-3b-instruct | $0 / $0 (local) | ✅ Fallback |

## Prompt Templates (`Templates/v1/`)

### `system.j2`
System instructions with the CAG cache context injected via `{{ cacheContext }}`. Supports Scriban conditionals for future adaptive prompting (e.g., `{% if projectType == "mobile" %}...{% end %}`).

### `user.j2`
User message wrapping the meeting summary via `{{ meetingSummary }}`.

## Endpoints

| Method | Path | Description |
|--------|------|-------------|
| GET | `/estimate?meetingSummary=...` | SSE stream → text chunks → metadata → done |
| GET | `/estimation-context` | System prompt + cache files for UI sidebar |
| GET | `/health` | Health check |

## Getting Started

```bash
# Infrastructure (Redis + Aspire Dashboard)
cd backend && docker compose up -d

# Backend API (http://localhost:5000)
cd backend && dotnet run --launch-profile http

# Frontend UI (http://localhost:3000)
cd ui && npm install && npm run dev
```

## License

MIT
