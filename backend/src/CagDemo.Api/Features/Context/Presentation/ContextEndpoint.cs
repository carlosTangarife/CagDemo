using CagDemo.Framework;
using CagDemo.Infrastructure.Ai;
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
           .Produces<object>(200);
    }

    private static async Task<IResult> HandleAsync(IOptions<LlmSettings> llmOptions)
    {
        string basePath = AppContext.BaseDirectory;

        string version = llmOptions.Value.PromptVersion;
        string promptPath = Path.Combine(basePath, "Templates", version, "system.j2");
        string systemPrompt = File.Exists(promptPath)
            ? await File.ReadAllTextAsync(promptPath)
            : string.Empty;

        string cachePath = Path.Combine(basePath, "Cache");
        var cacheFiles = new List<object>();

        if (Directory.Exists(cachePath))
        {
            foreach (string filePath in Directory.GetFiles(cachePath, "*.md").OrderBy(f => f))
            {
                cacheFiles.Add(new
                {
                    name = Path.GetFileName(filePath),
                    content = await File.ReadAllTextAsync(filePath)
                });
            }
        }

        return Results.Ok(new { systemPrompt, cacheFiles });
    }
}
