using CagDemo.Features.Estimation.Domain;

namespace CagDemo.Infrastructure.Templates;

public interface ITemplateRenderer
{
    Task<(string SystemPrompt, string UserPrompt)> RenderPromptsAsync(
        string version,
        string cacheContext,
        EstimationRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the raw, unrendered system template (<c>system.j2</c>) for a prompt version,
    /// or an empty string if it does not exist. Used to display the active prompt in the UI.
    /// </summary>
    Task<string> GetSystemTemplateAsync(string version, CancellationToken cancellationToken = default);
}
