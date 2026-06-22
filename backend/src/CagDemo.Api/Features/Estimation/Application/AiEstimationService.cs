using System.Runtime.CompilerServices;
using CagDemo.Features.Estimation.Domain;
using CagDemo.Infrastructure.Templates;
using Microsoft.Extensions.AI;

namespace CagDemo.Features.Estimation.Application;

public class AiEstimationService : IEstimationService
{
    private readonly IChatClient _client;
    private readonly ITemplateRenderer _templateRenderer;
    private readonly string _promptVersion;
    private readonly ChatOptions? _defaultOptions;
    private readonly string _provider;
    private readonly string _model;

    public AiEstimationService(
        IChatClient client,
        ITemplateRenderer templateRenderer,
        string promptVersion,
        ChatOptions? defaultOptions = null,
        string provider = "unknown",
        string model = "unknown")
    {
        _client = client;
        _templateRenderer = templateRenderer;
        _promptVersion = promptVersion;
        _defaultOptions = defaultOptions;
        _provider = provider;
        _model = model;
    }

    public async IAsyncEnumerable<EstimationUpdate> EstimateProjectStreamAsync(
        EstimationRequest request,
        string cacheContext,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Description))
        {
            throw new ArgumentException("Description cannot be null or empty.", nameof(request));
        }

        var (systemPrompt, userPrompt) = await _templateRenderer.RenderPromptsAsync(
            _promptVersion, cacheContext, request, cancellationToken);

        List<ChatMessage> messages =
        [
            new(ChatRole.System, systemPrompt),
            new(ChatRole.User, userPrompt)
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
