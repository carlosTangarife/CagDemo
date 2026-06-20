namespace CagDemo.Abstractions;

public interface ITemplateRenderer
{
    Task<(string SystemPrompt, string UserPrompt)> RenderPromptsAsync(
        string version,
        string cacheContext,
        string meetingSummary,
        CancellationToken cancellationToken = default);
}
