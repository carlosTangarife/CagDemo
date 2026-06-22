using CagDemo.Framework;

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

    private static async Task<IResult> HandleAsync()
    {
        string basePath = AppContext.BaseDirectory;

        string promptPath = Path.Combine(basePath, "Templates", "system_prompt.md");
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
