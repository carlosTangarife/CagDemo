using System.Runtime.CompilerServices;
using CagDemo.Abstractions;
using Microsoft.Extensions.AI;

namespace CagDemo.Infrastructure.Ai;

public class AiEstimationService : IEstimationService
{
    private readonly IChatClient _client;
    private readonly string _promptTemplatePath;
    private readonly ChatOptions? _defaultOptions;
    private readonly string _provider;
    private readonly string _model;

    public AiEstimationService(
        IChatClient client,
        ChatOptions? defaultOptions = null,
        string provider = "unknown",
        string model = "unknown")
    {
        _client = client;
        _promptTemplatePath = Path.Combine(AppContext.BaseDirectory, "Templates", "system_prompt.md");
        _defaultOptions = defaultOptions;
        _provider = provider;
        _model = model;
    }

    public async IAsyncEnumerable<EstimationUpdate> EstimateProjectStreamAsync(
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

        int inputTokens = 0;
        int outputTokens = 0;
        string? finishReason = null;

        await foreach (ChatResponseUpdate update in _client
            .GetStreamingResponseAsync(messages, _defaultOptions, cancellationToken))
        {
            if (update.FinishReason is { } reason)
            {
                finishReason = reason.ToString();
            }

            if (!string.IsNullOrEmpty(update.Text))
            {
                yield return new EstimationUpdate(Text: update.Text);
            }

            if (update.Contents is { Count: > 0 } contents)
            {
                foreach (AIContent content in contents)
                {
                    if (content is UsageContent usageContent)
                    {
                        inputTokens = (int)(usageContent.Details.InputTokenCount ?? inputTokens);
                        outputTokens = (int)(usageContent.Details.OutputTokenCount ?? outputTokens);
                    }
                }
            }
        }

        yield return new EstimationUpdate(Metadata: new CallMetadata(
            Provider: _provider,
            Model: _model,
            InputTokens: inputTokens,
            OutputTokens: outputTokens,
            FromCache: false,
            DurationMs: 0,
            FinishReason: finishReason,
            CostEstimateUsd: 0));
    }
}
