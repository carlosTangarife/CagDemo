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

    public async Task<EstimationOutcome> ExecuteAsync(
        EstimationRequest request,
        string cacheContext,
        CancellationToken cancellationToken = default)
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

        // MEAI derives the JSON Schema from EstimationResult, attaches it with the
        // provider's native mechanism, and retries if the JSON doesn't fit.
        ChatResponse<EstimationResult> response = await _client.GetResponseAsync<EstimationResult>(
            messages, _defaultOptions, useJsonSchemaResponseFormat: true, cancellationToken: cancellationToken);

        EstimationResult result = response.Result; // throws if it can't deserialize after retries

        var metadata = new CallMetadata(
            Provider: _provider,
            Model: _model,
            InputTokens: (int)(response.Usage?.InputTokenCount ?? 0),
            OutputTokens: (int)(response.Usage?.OutputTokenCount ?? 0),
            FromCache: false,
            DurationMs: 0,
            FinishReason: response.FinishReason?.ToString(),
            CostEstimateUsd: 0);

        return new EstimationOutcome(result, metadata);
    }
}
