using CagDemo.Features.Estimation.Domain;
using CagDemo.Infrastructure;
using CagDemo.Infrastructure.Templates;
using FluentValidation;
using Microsoft.Extensions.AI;

namespace CagDemo.Features.Estimation.Application;

public class AiEstimationService : IEstimationService
{
    private readonly IChatClient _client;
    private readonly ITemplateRenderer _templateRenderer;
    private readonly string _promptVersion;
    private readonly IValidator<EstimationResult> _resultValidator;
    private readonly IMetricsRecorder _metrics;
    private readonly int _maxContentRetries;
    private readonly ChatOptions? _defaultOptions;
    private readonly string _provider;
    private readonly string _model;

    public AiEstimationService(
        IChatClient client,
        ITemplateRenderer templateRenderer,
        string promptVersion,
        IValidator<EstimationResult> resultValidator,
        IMetricsRecorder metrics,
        int maxContentRetries = 2,
        ChatOptions? defaultOptions = null,
        string provider = "unknown",
        string model = "unknown")
    {
        _client = client;
        _templateRenderer = templateRenderer;
        _promptVersion = promptVersion;
        _resultValidator = resultValidator;
        _metrics = metrics;
        _maxContentRetries = maxContentRetries;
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

        // Content-level fix+retry loop (mimics Instructor): MEAI already retries on SCHEMA failure;
        // here we add the BUSINESS-rule loop. On a coherence failure we append the model's previous
        // answer + the validation error and re-ask. A valid result — including a graceful decline
        // (Status != Estimated) — returns immediately. Exhausting the budget throws (no failover).
        for (int attempt = 0; ; attempt++)
        {
            ChatResponse<EstimationResult> response = await _client.GetResponseAsync<EstimationResult>(
                messages, _defaultOptions, useJsonSchemaResponseFormat: true, cancellationToken: cancellationToken);

            EstimationResult result = response.Result; // throws if it can't deserialize after MEAI's schema retries

            var validation = _resultValidator.Validate(result);
            if (validation.IsValid)
            {
                return new EstimationOutcome(result, BuildMetadata(response));
            }

            string error = validation.Errors[0].ErrorMessage;
            if (attempt >= _maxContentRetries)
            {
                throw new IncoherentEstimationException(error);
            }

            _metrics.RecordContentRetry(_provider, attempt + 1, "validation");
            messages.Add(new ChatMessage(ChatRole.Assistant, response.Text));
            messages.Add(new ChatMessage(ChatRole.User,
                $"Your previous answer failed validation: {error}. " +
                "Return a corrected EstimationResult that satisfies both the schema and the business rules."));
        }
    }

    private CallMetadata BuildMetadata(ChatResponse<EstimationResult> response) => new(
        Provider: _provider,
        Model: _model,
        InputTokens: (int)(response.Usage?.InputTokenCount ?? 0),
        OutputTokens: (int)(response.Usage?.OutputTokenCount ?? 0),
        FromCache: false,
        DurationMs: 0,
        FinishReason: response.FinishReason?.ToString(),
        CostEstimateUsd: 0);
}
