using System.Runtime.CompilerServices;
using CagDemo.Abstractions;
using Microsoft.Extensions.AI;

namespace CagDemo.Infrastructure.Ai;

public class AiEstimationService : IEstimationService
{
    private readonly IChatClient _client;
    private readonly string _promptTemplatePath;
    private readonly ChatOptions? _defaultOptions;

    public AiEstimationService(IChatClient client, ChatOptions? defaultOptions = null)
    {
        _client = client;
        _promptTemplatePath = Path.Combine(AppContext.BaseDirectory, "Templates", "system_prompt.md");
        _defaultOptions = defaultOptions;
    }

    public async IAsyncEnumerable<string> EstimateProjectStreamAsync(
        string meetingSummary,
        string cacheContext,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(meetingSummary))
        {
            throw new ArgumentException("Meeting summary cannot be null or empty.", nameof(meetingSummary));
        }

        if (!File.Exists(_promptTemplatePath))
        {
            throw new FileNotFoundException($"System prompt template not found at: {_promptTemplatePath}");
        }

        string promptTemplate = await File.ReadAllTextAsync(_promptTemplatePath, cancellationToken);
        string systemInstructions = promptTemplate.Replace("{cacheContext}", cacheContext);

        List<ChatMessage> messages =
        [
            new(ChatRole.System, systemInstructions),
            new(ChatRole.User, $"Analyze the following client meeting summary and estimate the project:\n\n{meetingSummary}")
        ];

        await foreach (ChatResponseUpdate update in _client
            .GetStreamingResponseAsync(messages, _defaultOptions, cancellationToken))
        {
            if (!string.IsNullOrEmpty(update.Text))
            {
                yield return update.Text;
            }
        }
    }
}
