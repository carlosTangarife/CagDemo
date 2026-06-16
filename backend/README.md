# CagDemo Backend

.NET 8 Minimal API that streams AI-powered software project estimations using Cache-Augmented Generation (CAG).

## Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/)

---

## Infrastructure

All infrastructure services are declared in `docker-compose.yml` (this folder).

```bash
# Start Redis + Aspire observability dashboard
cd backend
docker compose up -d

# Stop
docker compose down
```

| Service | Port | Purpose |
|---|---|---|
| Redis | `6379` | KV cache layer (guardrail) |
| Aspire Dashboard UI | `18888` | Observability — traces, metrics, logs |
| Aspire OTLP endpoint | `18889` | Telemetry ingestion (backend sends here) |

---

## Running the API

```bash
cd backend
ASPNETCORE_ENVIRONMENT=Development dotnet run
```

| Endpoint | URL |
|---|---|
| API | `http://localhost:5000` |
| Swagger UI | `http://localhost:5000/swagger` |

> **Note:** `appsettings.Development.json` (git-ignored) holds the real API keys.  
> Copy `appsettings.json` → `appsettings.Development.json` and fill in the keys before running.

---

## Observability

### Aspire Dashboard — `http://localhost:18888`

Open this URL after `docker compose up -d`. No login required (anonymous access enabled).

The dashboard surfaces three pillars:

#### Traces
Every HTTP request becomes a distributed trace with child spans:

| Span | What it shows |
|---|---|
| `GET /estimate` | Full request duration including streaming |
| `provider.call` | Which LLM provider was called (tag: `provider`) |
| Outgoing HTTP | Calls to Gemini / OpenAI / Anthropic APIs |

**How to read a trace:**
1. Go to **Traces** tab
2. Click any `GET /estimate` trace
3. Expand child spans to see cache hit/miss and which provider responded

#### Metrics
Aggregate counters exposed from the app:

| Metric | Description |
|---|---|
| `cagdemo.cache.hits` | Requests served from Redis without calling the LLM |
| `cagdemo.cache.misses` | Requests that triggered a real LLM call |
| `cagdemo.provider.failovers` | Times a provider failed and fallback triggered (tag: `provider`) |
| `http.server.request.duration` | ASP.NET Core request latency (auto-instrumented) |

**How to view metrics:**
1. Go to **Metrics** tab
2. Select resource `CagDemo`
3. Pick any metric from the dropdown

#### Logs
Structured logs from all services, correlated with their traces:

| Prefix | Source | Example |
|---|---|---|
| `[Cache]` | `CachedEstimationService` | `[Cache] HIT estimation:a1b2...` |
| `[SSE]` | `EstimationEndpoint` | `[SSE] chunk #1 at 14:32:01.123` |
| *(warning)* | `ResilientEstimationService` | `Provider 'gemini' failed — falling back to next` |

**How to view logs:**
1. Go to **Structured Logs** tab
2. Filter by resource `CagDemo`
3. Click any log entry to see its full trace context

---

## Configuration

### OTLP endpoint
By default the app sends telemetry to the local Aspire dashboard:

```json
// appsettings.json
"Observability": {
  "OtlpEndpoint": "http://localhost:18889"
}
```

Point this to any OTLP-compatible backend (Jaeger, Grafana Tempo, Datadog, etc.) to switch exporters with no code changes.

### LLM providers
Configure in `appsettings.Development.json` (never commit API keys):

```json
"Llm": {
  "Gemini":    { "Enabled": true,  "ApiKey": "YOUR_KEY", "Model": "gemini-2.5-flash" },
  "OpenAI":    { "Enabled": true,  "ApiKey": "YOUR_KEY", "Model": "gpt-4o-mini" },
  "Anthropic": { "Enabled": false, "ApiKey": "YOUR_KEY", "Model": "claude-sonnet-4-6" },
  "Resilience": {
    "PrimaryProvider":   "gemini",
    "SecondaryProvider": "openai",
    "TertiaryProvider":  "anthropic"
  }
}
```

### Redis
```json
"Redis": {
  "ConnectionString": "localhost:6379",
  "TtlSeconds": 3600
}
```
