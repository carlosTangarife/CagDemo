using CagDemo.Framework;
using CagDemo.Infrastructure.Ai;
using CagDemo.Infrastructure.Cache;
using CagDemo.Infrastructure.Templates;
using Microsoft.Extensions.Options;

namespace CagDemo.Features.Context.Presentation;

public class ContextEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/estimation-context", HandleAsync)
           .WithName("GetEstimationContext")
           .WithSummary("Returns the active system prompt and CAG cache files for sidebar display")
           .WithTags("Context")
           .Produces<EstimationContextResponse>(200);
    }

    internal static async Task<IResult> HandleAsync(
        IOptions<LlmSettings> llmOptions,
        ICacheService cache,
        ITemplateRenderer renderer)
    {
        string version = llmOptions.Value.PromptVersion;
        string systemPrompt = await renderer.GetSystemTemplateAsync(version);
        IReadOnlyList<CacheFile> cacheFiles = await cache.GetCacheFilesAsync();

        return Results.Ok(new EstimationContextResponse(systemPrompt, cacheFiles));
    }
}
