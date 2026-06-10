# Backend Standards

## Architecture: Vertical Slice Architecture (VSA)

Each use case lives in its own folder under `Features/`. A slice owns its endpoint, request DTO, and any logic specific to that use case. Shared technical concerns live in `Infrastructure/` and `Abstractions/`.

```
backend/
  Features/
    {UseCase}/
      {UseCase}Endpoint.cs    ← IEndpoint implementation + handler
      {UseCase}Request.cs     ← request DTO (record)
  Infrastructure/
    Cache/
      LocalFileCacheService.cs
    Gemini/
      GeminiEstimationService.cs
      GeminiSettings.cs
  Abstractions/
    ICacheService.cs
    IEstimationService.cs
    IEndpoint.cs
  Extensions/
    EndpointExtensions.cs     ← AddEndpoints() + MapEndpoints() discovery
  Program.cs
  CagDemo.csproj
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

## CAG Request Flow

```
GET /estimate?meetingSummary=...
        │
        ▼
EstimationEndpoint.HandleAsync()
        │
        ├─► ICacheService.GetConsolidatedCacheAsync()
        │     reads Cache/*.md → wraps each file in delimiters → concatenated string
        │
        ├─► Templates/system_prompt.md  ← {cacheContext} placeholder replaced at runtime
        │
        └─► IEstimationService.EstimateProjectStreamAsync(summary, cacheContext)
              calls Google.GenAI GenerateContentStreamAsync
              yields string chunks
                    │
                    ▼
              SSE response: data: {"text":"..."}\n\n  (flushed per chunk)
```

---

## SSE Streaming Convention

Endpoint sets `Content-Type: text/event-stream` and flushes after each chunk:

```csharp
response.ContentType = "text/event-stream";
response.Headers.CacheControl = "no-cache";

await foreach (string chunk in stream.WithCancellation(ct))
{
    string payload = JsonSerializer.Serialize(new { text = chunk });
    await response.WriteAsync($"data: {payload}\n\n", ct);
    await response.Body.FlushAsync(ct);
}
```

Chunks are JSON-encoded because markdown contains raw newlines — a bare `\n` inside an SSE `data:` field breaks the protocol. JSON escapes them as `\n` inside the string.

Use GET (not POST) for SSE endpoints. The browser's native `EventSource` API only supports GET.

---

## DI Lifetimes

| Service | Lifetime | Reason |
|---------|----------|--------|
| `ICacheService` | Singleton | Idempotent filesystem reads; safe to share |
| `IEstimationService` | Singleton | `Google.GenAI.Client` is an HTTP client wrapper — Singleton avoids socket exhaustion |
| `IEndpoint` implementations | Transient | Registered by the discovery mechanism; stateless |

---

## Configuration

- `appsettings.json` holds `GeminiSettings.ApiKey` and `GeminiSettings.Model`
- The API key must never be committed — set it via `appsettings.Development.json` (git-ignored) or environment variable `GeminiSettings__ApiKey`
- All settings are bound via `IOptions<T>` pattern; the section name is the `const string SectionName` on the model class
- `Directory.Packages.props` is the single source of truth for NuGet versions — never set `Version` on a `<PackageReference>` in the `.csproj`

---

## Adding Knowledge to the Cache

Drop any `.md` file into `Cache/`. The `.csproj` copies all `Cache/*.md` to the output directory via `PreserveNewest`. No code changes needed.

---

## Extending the Service

| Goal | Action |
|------|--------|
| Swap LLM backend | Implement `IEstimationService`, re-register in `Program.cs` |
| Change context loading (e.g., DB, remote store) | Implement `ICacheService`, re-register in `Program.cs` |
| Add a new API endpoint | Create `Features/{Name}/{Name}Endpoint.cs` implementing `IEndpoint` |
| Change prompt format/output structure | Edit `Templates/system_prompt.md` — no code changes |

---

## Planned Evolution: CAG → RAG

This project is intentionally CAG-first. The static cache works well for a small number of reference examples. The planned next phase is RAG (Retrieval-Augmented Generation): replace `LocalFileCacheService` with an implementation that embeds documents and performs semantic search against a vector store, returning only the most relevant examples per request. `ICacheService` is the seam for that swap — no other layers change.
