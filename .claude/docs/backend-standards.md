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
- Each slice's `DependencyInjection.cs` registers its own services
- Cross-cutting modules register in their own `DependencyInjection.cs` or in `Extensions/`
- `Program.cs` calls `Add{Llm|Guardrail|Endpoint}Services()` in order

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

## Dependency Injection Architecture

```
Program.cs
  ├── AddObservability()         ← Extensions/ObservabilityExtensions.cs
  ├── AddLlmServices()           ← Extensions/LlmExtensions.cs (registers providers + infra)
  ├── AddGuardrails()            ← Extensions/GuardrailExtensions.cs (registers Redis + decorator chain)
  └── AddEndpoints()             ← Extensions/EndpointExtensions.cs (scans IEndpoint)
```

**The decorator chain (registered in GuardrailExtensions):**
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
3. Add `Add{Provider}Provider()` method in `Extensions/LlmExtensions.cs`
4. Add pricing config under the provider in `appsettings.json`
5. Add provider key to `Llm.Resilience` order in `appsettings.json`

### New decorator in estimation pipeline
1. Create class in `Features/Estimation/Infrastructure/` implementing `IEstimationService`
2. Insert it in the decorator chain in `Features/Estimation/DependencyInjection.cs`
