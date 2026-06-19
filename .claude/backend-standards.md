# Backend Standards

## Architecture: Vertical Slice Architecture (VSA)

Each use case lives in its own folder under `Features/`. A slice owns its endpoint, request DTO, and any logic specific to that use case. Shared technical concerns live in `Infrastructure/` and `Abstractions/`.

```
backend/
  Features/
    Context/
      ContextEndpoint.cs        ← GET /estimation-context (system prompt + cache files)
    Estimation/
      EstimationEndpoint.cs     ← GET /estimate (main SSE stream)
      SseWriter.cs              ← SSE protocol helper; formats text/metadata/done/degraded events
      EstimationRequest.cs      ← request DTO (record)
    Health/
      HealthEndpoint.cs         ← GET /health
  Infrastructure/
    Ai/
      AiEstimationService.cs    ← MEAI IChatClient wrapper; yields EstimationUpdate stream
      LlmSettings.cs            ← top-level config; holds per-provider ProviderSettings
      ProviderSettings.cs       ← ApiKey + Model + Enabled + MaxOutputTokens + pricing per provider
      IPricingService.cs        ← interface for cost calculation
      PricingService.cs         ← cost calculator from config dictionary
      ResilienceSettings.cs     ← PrimaryProvider / SecondaryProvider / TertiaryProvider
    Cache/
      LocalFileCacheService.cs  ← reads Cache/*.md, implements ICacheService
    Guardrails/
      CachedEstimationService.cs ← Redis decorator: cache hit/miss + metrics via IMetricsRecorder
      RedisSettings.cs
    MetricsRecorder.cs          ← IMetricsRecorder implementation; wraps Telemetry static
    Resilience/
      ResilientEstimationService.cs ← provider failover via Channel<EstimationUpdate>
      ServiceDegradedException.cs
    Telemetry.cs                ← ActivitySource + Meter (7 counters + 2 histograms)
  Abstractions/
    CallMetadata.cs             ← record: Provider, Model, InputTokens, OutputTokens, FromCache, DurationMs, FinishReason, CostEstimateUsd
    EstimationUpdate.cs         ← discriminated union: Text chunk OR Metadata
    ICacheService.cs
    IEndpoint.cs
    IEstimationService.cs       ← yields IAsyncEnumerable<EstimationUpdate>
    IMetricsRecorder.cs         ← interface for recording OTel metrics
  Extensions/
    EndpointExtensions.cs       ← AddEndpoints() + MapEndpoints() discovery
    GuardrailExtensions.cs      ← AddGuardrails(): wires IMetricsRecorder + CachedEstimationService over ResilientEstimationService
    LlmExtensions.cs            ← AddLlmProviders(): registers keyed AiEstimationService + IPricingService
    ObservabilityExtensions.cs  ← AddObservability(): OpenTelemetry + OTLP exporter
  Cache/
    *.md                        ← reference estimation examples (CAG context)
  Templates/
    system_prompt.md            ← prompt template; {cacheContext} replaced at runtime
  docker-compose.yml            ← Redis + Aspire Dashboard
  Program.cs
  CagDemo.csproj
  Directory.Packages.props      ← single source of truth for NuGet versions
```

**Rule:** `Program.cs` must never reference a specific feature class directly. All endpoint registration goes through `app.MapEndpoints()`.

---

## IEndpoint Pattern

Every endpoint implements `IEndpoint`:

```csharp
public interface IEndpoint
{
    void MapEndpoint(IEndpointRouteBuilder app);
}
```

`AddEndpoints(Assembly)` scans the assembly for all non-abstract `IEndpoint` implementations and registers them as `Transient`. `MapEndpoints()` resolves them from DI and calls `MapEndpoint` on each.

Adding a new feature = create the slice folder + implement `IEndpoint`. No changes to `Program.cs`.

---

## Service Decorator Chain

```
IEstimationService (what endpoints see)
    └── CachedEstimationService          ← Redis KV cache + cache hit/miss metrics
            └── ResilientEstimationService    ← provider failover via Channel<EstimationUpdate>
                    ├── AiEstimationService("gemini")    ← primary
                    ├── AiEstimationService("openai")    ← secondary
                    └── AiEstimationService("anthropic") ← tertiary
```

**Supporting injected services (not decorators):**
- `IMetricsRecorder` — used by `CachedEstimationService` and `EstimationEndpoint` to record OTel metrics
- `IPricingService` — used by `EstimationEndpoint` to calculate cost from token counts

**DI registration detail:** `ResilientEstimationService` is registered as its **concrete type only** (not as `IEstimationService`). `GuardrailExtensions` resolves it by concrete type to wrap it in `CachedEstimationService`, which is the only `IEstimationService` in the container. This avoids circular resolution. If `ResilientEstimationService` were also registered as `IEstimationService`, resolving `IEstimationService` inside `CachedEstimationService` would cycle back to itself.

---

## EstimationUpdate: Discriminated Union

`IEstimationService` yields `IAsyncEnumerable<EstimationUpdate>` instead of `IAsyncEnumerable<string>`. This lets token metadata flow through the same stream channel without breaking any layer:

```csharp
public record EstimationUpdate(string? Text = null, CallMetadata? Metadata = null);
```

- `AiEstimationService` yields N text updates then one final metadata update (with `DurationMs: 0`).
- `ResilientEstimationService` forwards every `EstimationUpdate` transparently.
- `CachedEstimationService` buffers only `Text` chunks for Redis storage; passes the `Metadata` chunk through unchanged.
- `EstimationEndpoint` dispatches by type: text → SSE `data:`, metadata → SSE `event: metadata`, then emits `event: done`.

---

## CAG Request Flow

```
GET /estimate?meetingSummary=...
        │
        ▼
EstimationEndpoint.HandleAsync()
        │
        ├─► ICacheService.GetConsolidatedCacheAsync()
        │     reads Cache/*.md → wraps each file in XML-style delimiters → concatenated string
        │
        ├─► Templates/system_prompt.md  ← {cacheContext} replaced at runtime
        │
        └─► IEstimationService.EstimateProjectStreamAsync(summary, cacheContext)
              │  (decorator chain: cache check → provider failover → MEAI IChatClient)
              └─► yields EstimationUpdate stream
                        │
                        ├─ Text updates    → data: {"text":"..."}\n\n  (flushed per chunk)
                        ├─ Metadata update → event: metadata\ndata: {...}\n\n
                        └─ (endpoint adds) → event: done\ndata: {}\n\n
```

---

## SSE Streaming Convention

`SseWriter` encapsulates all SSE protocol formatting. The endpoint sets headers, then delegates writing to it:

```csharp
var sse = new SseWriter(response);

await foreach (EstimationUpdate update in stream.WithCancellation(ct))
{
    switch (update)
    {
        case { Text: { } text }:
            await sse.WriteTextAsync(text, ct);
            break;
        case { Metadata: { } meta }:
            CallMetadata enriched = Enrich(meta, stopwatch, pricing);
            if (!enriched.FromCache) { metrics.RecordLlmCall(enriched); }
            await sse.WriteMetadataAsync(enriched, ct);
            break;
    }
}
await sse.WriteDoneAsync(ct);
```

**Why JSON-encode text chunks?** Markdown contains raw newlines. A bare `\n` inside an SSE `data:` field breaks the protocol. JSON escapes them safely.

**Use GET (not POST) for SSE endpoints.** The browser's native `EventSource` API only supports GET.

**On `ServiceDegradedException`:** endpoint catches it and emits `event: service-degraded\ndata: {"error":"..."}` before closing the response.

---

## DI Lifetimes

| Service | Lifetime | Reason |
|---------|----------|--------|
| `ICacheService` | Singleton | Idempotent filesystem reads; safe to share |
| `AiEstimationService` (keyed) | Singleton | `IChatClient` is an HTTP client wrapper — Singleton avoids socket exhaustion |
| `ResilientEstimationService` | Singleton | Concrete-only registration; stateless |
| `CachedEstimationService` / `IEstimationService` | Singleton | Wraps singletons; `IDistributedCache` is thread-safe |
| `IMetricsRecorder` | Singleton | Wraps `Telemetry` static counters; thread-safe |
| `IPricingService` | Singleton | Builds dictionary from config at startup; immutable after |
| `IEndpoint` implementations | Transient | Registered by discovery mechanism; stateless |

---

## Observability

`ObservabilityExtensions.AddObservability()` wires OpenTelemetry with:
- **Traces:** ASP.NET Core + HttpClient + `ActivitySource("CagDemo")` + `ActivitySource("Microsoft.Extensions.AI")`
- **Metrics:** ASP.NET Core + HttpClient + `Meter("CagDemo")` + `Meter("Microsoft.Extensions.AI")`
- **Logs:** `ILogger` forwarded via OTLP

All signals export to `Observability:OtlpEndpoint` (default `http://localhost:18889`). The Aspire Dashboard Docker container receives them and exposes a UI at `http://localhost:18888`.

### Custom metrics (all prefixed `cagdemo.`)

| Metric | Type | Tags | Where recorded |
|--------|------|------|----------------|
| `cache.hits` | Counter | — | `CachedEstimationService` |
| `cache.misses` | Counter | — | `CachedEstimationService` |
| `provider.failovers` | Counter | `provider` | `ResilientEstimationService` |
| `provider.fallbacks` | Counter | `from_provider`, `to_provider` | `ResilientEstimationService` |
| `llm.retries` | Counter | `provider`, `attempt` | `ResilientEstimationService` |
| `llm.errors` | Counter | `provider`, `error_type` | `ResilientEstimationService` |
| `llm.finish_reasons` | Counter | `provider`, `model`, `reason` | `EstimationEndpoint` |
| `llm.input_tokens` | Counter | `provider`, `model` | `EstimationEndpoint` |
| `llm.output_tokens` | Counter | `provider`, `model` | `EstimationEndpoint` |
| `llm.duration_ms` | Histogram | `provider`, `model` | `EstimationEndpoint` |
| `llm.cost_usd` | Histogram | `provider`, `model` | `EstimationEndpoint` |

### Custom spans

`ResilientEstimationService` starts a `provider.call` span per provider attempt, tagged with `provider` and `attempt`, marked `Ok` / `Error`.

The `Microsoft.Extensions.AI` library emits its own internal spans (per-chat-call timing, token counts) — these are visible in Aspire because `ObservabilityExtensions` subscribes to `"Microsoft.Extensions.AI"` sources.

---

## Configuration

```json
{
  "Llm": {
    "Gemini":    { "Enabled": true,  "ApiKey": "", "Model": "gemini-2.5-flash", "MaxOutputTokens": 8192, "PricePerMillionInputTokens": 0.30, "PricePerMillionOutputTokens": 2.50 },
    "OpenAI":    { "Enabled": true,  "ApiKey": "", "Model": "gpt-4o-mini",     "MaxOutputTokens": 8192, "PricePerMillionInputTokens": 0.15, "PricePerMillionOutputTokens": 0.60 },
    "Anthropic": { "Enabled": false, "ApiKey": "", "Model": "claude-sonnet-4-6","MaxOutputTokens": 8192, "PricePerMillionInputTokens": 3.00, "PricePerMillionOutputTokens": 15.00 },
    "LmStudio": [
      { "Name": "llama3", "Model": "llama-3.2-3b-instruct", "Enabled": true, "Endpoint": "http://localhost:1234/v1", "MaxOutputTokens": 8192, "PricePerMillionInputTokens": 0.00, "PricePerMillionOutputTokens": 0.00 }
    ],
    "Resilience": {
      "PrimaryProvider":   "gemini",
      "SecondaryProvider": "openai",
      "TertiaryProvider":  "anthropic"
    }
  },
  "Redis": { "ConnectionString": "localhost:6379", "TtlSeconds": 3600 },
  "Observability": { "OtlpEndpoint": "http://localhost:18889" }
}
```

- API keys go in `appsettings.Development.json` (git-ignored). Never commit them.
- All settings use `IOptions<T>` with a `const string SectionName` on the settings class.
- `Directory.Packages.props` is the single source of truth for NuGet versions — never set `Version` on a `<PackageReference>` in `.csproj`.

---

## Redis Cache Key

```
estimation:{summaryHash}:{contextHash}:{modelFingerprint}
```

- **summaryHash** — SHA256 of normalized meeting summary (lowercase, trimmed), base64url-encoded
- **contextHash** — SHA256 of full Cache/*.md content; changes when examples are added/modified
- **modelFingerprint** — first 8 hex chars of SHA256(primaryProvider + model + system_prompt.md); computed once at startup by `GuardrailExtensions.ComputeModelFingerprint()`

This ensures stale entries are never served after a deployment that changes the model or prompt.

---

## Adding Knowledge to the Cache

Drop any `.md` file into `Cache/`. The `.csproj` copies all `Cache/*.md` to the output directory via `PreserveNewest`. No code changes needed. The next request produces a different `contextHash` and bypasses Redis.

---

## Adding a New LLM Provider

1. Add NuGet package to `CagDemo.csproj` + version in `Directory.Packages.props`
2. Add `ProviderSettings` property to `Infrastructure/Ai/LlmSettings.cs` (with `PricePerMillionInputTokens` and `PricePerMillionOutputTokens`)
3. Add `Add{Provider}Provider()` in `Extensions/LlmExtensions.cs` — registers a keyed `IEstimationService` wrapping the `IChatClient` with `new ChatClientBuilder(inner).UseLogging().UseOpenTelemetry().Build(sp)`
4. Add pricing config under the provider in `appsettings.json`
5. Add the provider key to `Llm.Resilience` order in `appsettings.json`

---

## Extending the Service

| Goal | Action |
|------|--------|
| Add a new API endpoint | Create `Features/{Name}/{Name}Endpoint.cs` implementing `IEndpoint` |
| Change context loading (DB, remote, vector store) | Implement `ICacheService`; re-register in `GuardrailExtensions` or `Program.cs` |
| Add a new cross-cutting concern (rate limiting, auth) | Create a new decorator implementing `IEstimationService`; insert into the chain in DI |
| Change prompt format/output structure | Edit `Templates/system_prompt.md` — no code changes |
| Add a new custom metric | Add instrument to `Telemetry.cs` + method to `IMetricsRecorder`/`MetricsRecorder` |
| Add a new LLM provider | See "Adding a New LLM Provider" above |

---

## Planned Evolution: CAG → RAG

Replace `LocalFileCacheService` (reads all files into every prompt) with a vector-search implementation that embeds documents and retrieves only the most semantically relevant examples per request. `ICacheService` is the seam — no other layers change.
