using System.Diagnostics;
using CagDemo.Features.Estimation.Domain;
using CagDemo.Infrastructure;
using CagDemo.Infrastructure.Ai;
using CagDemo.Infrastructure.Cache;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace CagDemo.Features.Estimation.Application;

/// <summary>
/// Orchestrates a single estimation use case: load the CAG cache context, invoke the estimation
/// service (cache → failover → LLM), validate business coherence, enrich the call metadata with
/// duration + cost, and record metrics for non-cache calls. Keeps the HTTP endpoint thin.
/// </summary>
public class EstimationHandler
{
    private readonly ICacheService _cache;
    private readonly IEstimationService _estimation;
    private readonly IPricingService _pricing;
    private readonly IMetricsRecorder _metrics;
    private readonly IValidator<EstimationResult> _resultValidator;
    private readonly string _promptVersion;
    private readonly ILogger<EstimationHandler> _logger;

    public EstimationHandler(
        ICacheService cache,
        IEstimationService estimation,
        IPricingService pricing,
        IMetricsRecorder metrics,
        IValidator<EstimationResult> resultValidator,
        IOptions<LlmSettings> llmOptions,
        ILogger<EstimationHandler> logger)
    {
        _cache = cache;
        _estimation = estimation;
        _pricing = pricing;
        _metrics = metrics;
        _resultValidator = resultValidator;
        _promptVersion = llmOptions.Value.PromptVersion;
        _logger = logger;
    }

    /// <summary>
    /// Runs the estimation use case for a request that has already passed input validation.
    /// </summary>
    /// <exception cref="ServiceDegradedException">All providers are unavailable.</exception>
    /// <exception cref="IncoherentEstimationException">The LLM result failed business-coherence validation.</exception>
    public async Task<EstimationResponse> HandleAsync(EstimationRequest request, CancellationToken cancellationToken = default)
    {
        string cacheContext = await _cache.GetConsolidatedCacheAsync();
        var stopwatch = Stopwatch.StartNew();

        EstimationOutcome outcome = await _estimation.ExecuteAsync(request, cacheContext, cancellationToken);

        // Business-rule coherence check on the deserialized object. Done before enrichment/metrics
        // so an incoherent (upstream) result is not counted as a successful call.
        var validation = _resultValidator.Validate(outcome.Result);
        if (!validation.IsValid)
        {
            string error = validation.Errors[0].ErrorMessage;
            _logger.LogWarning("[Estimate] result failed business validation: {Error}", error);
            throw new IncoherentEstimationException(error);
        }

        CallMetadata enriched = outcome.Metadata with
        {
            DurationMs = stopwatch.ElapsedMilliseconds,
            CostEstimateUsd = _pricing.CalculateCost(outcome.Metadata.Provider, outcome.Metadata.InputTokens, outcome.Metadata.OutputTokens)
        };

        if (!enriched.FromCache)
        {
            _metrics.RecordLlmCall(enriched.Provider, enriched.Model, enriched.InputTokens, enriched.OutputTokens, enriched.DurationMs);
            _metrics.RecordCost(enriched.Provider, enriched.Model, (double)enriched.CostEstimateUsd);

            if (enriched.FinishReason is not null)
            {
                _metrics.RecordFinishReason(enriched.Provider, enriched.Model, enriched.FinishReason);
            }
        }

        _logger.LogInformation("[Estimate] complete — provider {Provider}, {Phases} phases, {Ms}ms",
            enriched.Provider, outcome.Result.Phases.Count, enriched.DurationMs);

        return new EstimationResponse(outcome.Result, enriched, _promptVersion);
    }
}
