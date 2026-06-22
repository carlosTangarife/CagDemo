using CagDemo.Features.Estimation.Domain;

namespace CagDemo.Infrastructure.Templates;

public interface ITemplateRenderer
{
    Task<(string SystemPrompt, string UserPrompt)> RenderPromptsAsync(
        string version,
        string cacheContext,
        EstimationRequest request,
        CancellationToken cancellationToken = default);
}
