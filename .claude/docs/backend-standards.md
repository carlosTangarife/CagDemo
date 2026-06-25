# Backend Standards

## Project Structure

The backend follows **Vertical Slice Architecture (VSA)** with **Clean Architecture layers inside each slice**.

```
Features/{Name}/
  Domain/           ← pure business logic, no dependencies
  Application/      ← use case orchestration
  Infrastructure/   ← adapters to external systems
  Presentation/     ← HTTP endpoint
  DependencyInjection.cs
```

**Layer rules:**
- `Domain` — records, enums, interfaces. Zero dependencies on framework or external libs.
- `Application` — orchestrators, pure service implementations. Depends only on `Domain`.
- `Infrastructure` — decorators, adapters (cache, LLM providers). Implements `Domain` interfaces.
- `Presentation` — endpoint definitions, DTOs. Minimal logic — delegates to Application.

**Cross-cutting** lives in `Infrastructure/{Module}/`:
- `Infrastructure/Ai/` — LLM settings, provider config
- `Infrastructure/Cache/` — Redis settings, cache service
- `Infrastructure/Resilience/` — error classification, backoff strategies
- `Infrastructure/Templates/` — Scriban template engine
- `Infrastructure/Telemetry.cs`, `Infrastructure/MetricsRecorder.cs`, `Infrastructure/IMetricsRecorder.cs`

**Shared framework** in `Framework/`:
- `IEndpoint` — used by `EndpointExtensions` scanner

**DI Registration:**
- Each slice's `DependencyInjection.cs` registers its own services (e.g. `Features/Estimation/DependencyInjection.cs` → `AddEstimationFeature`)
- Cross-cutting infra registers in `Infrastructure/DependencyInjection.cs` → `AddSharedInfrastructure` (metrics recorder, CAG cache reader, template renderer)
- `Program.cs` calls `AddObservability()` → `AddSharedInfrastructure()` → `AddEstimationFeature()` → `AddEndpoints()` in order

## Namespace Convention

Namespaces **must** match folder paths exactly:
- `CagDemo.Features.Estimation.Domain`
- `CagDemo.Features.Estimation.Application`
- `CagDemo.Features.Estimation.Infrastructure`
- `CagDemo.Features.Estimation.Presentation`
- `CagDemo.Infrastructure.Cache`
- `CagDemo.Infrastructure.Ai`
- `CagDemo.Infrastructure.Resilience`
- `CagDemo.Infrastructure.Templates`
- `CagDemo.Framework`

## Coding Standards

- All code in English
- Use `{}` for every conditional and loop body, even single-line
- Namespaces match folder structure
- No `Version` on `<PackageReference>` — use `Directory.Packages.props`
- No secrets in `appsettings.json` — use `appsettings.Development.json` (gitignored)
- Use `InternalsVisibleTo` for test-only access (e.g., `ToSnakeCase`)
- Use **FluentValidation** for all input validation — never manual `if` blocks in endpoints
- Validators live in `Features/{Name}/Application/{Model}Validator.cs`
- Register via `AddValidatorsFromAssemblyContaining` in `Program.cs` (auto-scans assembly)
- **All metric recording goes through `IMetricsRecorder`** — never reference the static `Telemetry.*` instruments outside `MetricsRecorder` (tracing via the injected `ActivitySource` is fine)
- **Presentation stays thin**: endpoints validate input and map to HTTP; orchestration lives in an Application handler (e.g. `EstimationHandler`)

## Dependency Injection Architecture

```
Program.cs
  ├── AddObservability()         ← Extensions/ObservabilityExtensions.cs (OTel + ActivitySource)
  ├── AddSharedInfrastructure()  ← Infrastructure/DependencyInjection.cs (metrics, cache reader, renderer)
  ├── AddEstimationFeature()     ← Features/Estimation/DependencyInjection.cs (providers + pipeline + cache decorator + Redis + fingerprint)
  └── AddEndpoints()             ← Extensions/EndpointExtensions.cs (scans IEndpoint)
```

**The decorator chain (registered in `Features/Estimation/DependencyInjection.cs`):**
```
CachedEstimationDecorator    ← outermost (cache check)
  └── ProviderFailoverPipeline   ← middleware (provider failover)
       └── AiEstimationService     ← innermost (LLM call, keyed by provider name)
```

## Adding New Code

### New feature slice
1. Create `Features/{Name}/Presentation/{Name}Endpoint.cs` implementing `IEndpoint`
2. Create `Features/{Name}/Domain/` with models/interfaces
3. Create `Features/{Name}/Application/` with orchestrator
4. Create `Features/{Name}/Infrastructure/` with adapters
5. Create `Features/{Name}/DependencyInjection.cs` for DI registration
6. Small slices (Context, Health) may only need `Presentation/`

### New LLM provider
1. Add NuGet package + version in `Directory.Packages.props`
2. Add `ProviderSettings` property to `Infrastructure/Ai/LlmSettings.cs`
3. Add `Add{Provider}Provider()` method in `Features/Estimation/DependencyInjection.cs` (build the inner `IChatClient` + `ChatOptions`, then delegate to the shared `BuildService`)
4. Add pricing config under the provider in `appsettings.json`
5. Add provider key to `Llm.Resilience` order in `appsettings.json`

### New decorator in estimation pipeline
1. Create class in `Features/Estimation/Infrastructure/` implementing `IEstimationService`
2. Insert it in the decorator chain in `Features/Estimation/DependencyInjection.cs`

### New custom metric
1. Add a `Counter<long>`/`Histogram<…>` to `Infrastructure/Telemetry.cs` (uses the existing `_meter`)
2. Add a method to `Infrastructure/IMetricsRecorder.cs` and implement it in `Infrastructure/MetricsRecorder.cs`
3. Instrument the call site by injecting `IMetricsRecorder` — **never reference `Telemetry.*` instruments outside `MetricsRecorder`** (inject the `ActivitySource` for tracing)

### New input validation (FluentValidation)
1. Add a validator in `Features/{Name}/Application/{Model}Validator.cs` extending `AbstractValidator<T>`
2. No DI registration needed — `Program.cs` auto-scans via `AddValidatorsFromAssemblyContaining<EstimationRequestValidator>()`
3. Inject `IValidator<T>` where needed; preserve the exact error message the front-end expects (use `.WithMessage()`)

### Change the prompt template
Edit `Templates/{version}/system.j2` (the `{{ cacheContext }}` placeholder is filled at runtime). No code change.
Changing a template changes the `modelFingerprint`, so existing Redis entries are bypassed automatically.
`PromptVersion` (config) selects the version; `v1`/`v2`/… are retained as switchable sets.

### Add CAG reference examples
Drop any `.md` file into `Cache/` (the `.csproj` glob copies it to output). No code change — the next request
gets a different `contextHash` and bypasses the Redis response cache.

### Add an input guardrail (Layer 2 — moderation / injection / PII)
1. Extend `Infrastructure/Moderation/InputModerator.cs` with the new check (a heuristic, or a new
   `IContentModerationClient` for an external API).
2. Declare the **fail policy** explicitly. For a hard block: call `Handle(code, message)` — it records
   `RecordGuardrailTrigger` and throws `InputModerationException` (mapped to `400 + code`) unless
   `ShadowMode` is on. Add the `code` to `Framework/ApiError.cs` → `ApiErrorCodes`.
3. Guardrails run in `EstimationEndpoint` **before** `EstimationHandler` (pre-cache) — keep it that way,
   or an unsafe input gets a fast cached answer.
4. Ship new guardrails with `ShadowMode = true` first ("log first, block later"), watch the
   `cagdemo.guardrail.triggers` metric, then switch to enforcing.

### Output validation & the content-retry loop (Layer 5 + fix/retry)
- Business rules live in `EstimationResultValidator` and are **status-aware**: full coherence rules when
  `Status == Estimated`; empty-phases/zero-totals when declined. A valid decline is not an error.
- The retry loop lives **inside `AiEstimationService`** (it owns the `ChatMessage` list — the only place
  that can append the validation error and re-ask, Instructor-style). This is **content** retry,
  governed by `MaxContentRetries` — distinct from the **transport** retry in `ProviderFailoverPipeline`
  (`MaxRetriesPerProvider`, rate-limit/timeout/5xx). Don't conflate them.
- Exhausting content retries throws `IncoherentEstimationException`, which `ProviderFailoverPipeline`
  **propagates without failover** (a different provider won't fix incoherent output — D4) → `502 code: incoherent`.
- Because validation is inside the inner service, only valid results ever reach the cache decorator.

### Change the result contract / add a declined outcome
`EstimationResult.Status` (`EstimationStatus`) is the discriminator for graceful degradation. To represent
a new degraded outcome, add an enum value and a `When(...)` branch in `EstimationResultValidator`; the
frontend branches on `result.status`. A coherent hallucination that sums correctly is **not** caught by
any current layer — that requires LLM-as-judge (not yet implemented).
