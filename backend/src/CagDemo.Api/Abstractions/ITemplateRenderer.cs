using CagDemo.Features.Estimation;

namespace CagDemo.Abstractions;

public interface ITemplateRenderer
{
    Task<(string SystemPrompt, string UserPrompt)> RenderPromptsAsync(
        string version,
        string cacheContext,
        EstimationRequest request,
        CancellationToken cancellationToken = default);
}
