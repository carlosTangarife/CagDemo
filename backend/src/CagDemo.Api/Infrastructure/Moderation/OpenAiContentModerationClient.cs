using System.ClientModel;
using OpenAI.Moderations;

namespace CagDemo.Infrastructure.Moderation;

/// <summary>
/// <see cref="IContentModerationClient"/> backed by the OpenAI Moderation API. Registered only when
/// the OpenAI provider is enabled with an API key (see Estimation DI). The fail policy on a *flag*
/// is exception; transport failures are handled (fail-open) by the caller.
/// </summary>
public sealed class OpenAiContentModerationClient : IContentModerationClient
{
    private readonly ModerationClient _client;

    public OpenAiContentModerationClient(string apiKey, string model)
    {
        _client = new ModerationClient(model, new ApiKeyCredential(apiKey));
    }

    public async Task<bool> IsFlaggedAsync(string text, CancellationToken cancellationToken = default)
    {
        ClientResult<ModerationResult> result = await _client.ClassifyTextAsync(text, cancellationToken);
        return result.Value.Flagged;
    }
}
