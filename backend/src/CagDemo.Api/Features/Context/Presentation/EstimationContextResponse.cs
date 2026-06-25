using CagDemo.Infrastructure.Cache;

namespace CagDemo.Features.Context.Presentation;

/// <summary>
/// Typed response for <c>GET /estimation-context</c>: the active system prompt and the CAG
/// reference examples, for sidebar display. Serializes to <c>{ systemPrompt, cacheFiles: [{ name, content }] }</c>.
/// </summary>
public record EstimationContextResponse(string SystemPrompt, IReadOnlyList<CacheFile> CacheFiles);
