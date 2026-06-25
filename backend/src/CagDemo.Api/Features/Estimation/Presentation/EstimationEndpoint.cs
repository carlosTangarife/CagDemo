using System.Diagnostics;
using CagDemo.Features.Estimation.Domain;
using CagDemo.Framework;
using CagDemo.Infrastructure;
using CagDemo.Infrastructure.Ai;
using CagDemo.Infrastructure.Cache;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace CagDemo.Features.Estimation.Presentation;

public class EstimationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("/estimate", HandleAsync)
           .WithName("Estimate")
           .WithSummary("Generates a typed AI-powered software project estimation using CAG")
           .WithTags("Estimation")
           .Accepts<EstimationRequest>("application/json")
           .Produces<EstimationResponse>(200)
           .ProducesProblem(400)
           .ProducesProblem(500)
           .ProducesProblem(503);
    }

    internal static async Task<IResult> HandleAsync(
        EstimationRequest body,
        IEstimationService estimation,
        ICacheService cache,
        IMetricsRecorder metrics,
        IPricingService pricing,
        IValidator<EstimationRequest> requestValidator,
        IValidator<EstimationResult> resultValidator,
        IOptions<LlmSettings> llmOptions,
        ILogger<EstimationEndpoint> logger,
        CancellationToken ct)
    {
        var request = body with { Description = body.Description?.Trim() ?? string.Empty };

        var requestValidation = requestValidator.Validate(request);
        if (!requestValidation.IsValid)
        {
            return Results.BadRequest(new { error = requestValidation.Errors[0].ErrorMessage });
        }

        string cacheContext = await cache.GetConsolidatedCacheAsync();
        var stopwatch = Stopwatch.StartNew();

        EstimationOutcome outcome;
        try
        {
            outcome = await estimation.ExecuteAsync(request, cacheContext, ct);
        }
        catch (ServiceDegradedException ex)
        {
            logger.LogWarning(ex, "[Estimate] service degraded");
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        // Business-rule coherence check on the deserialized object.
        var resultValidation = resultValidator.Validate(outcome.Result);
        if (!resultValidation.IsValid)
        {
            logger.LogWarning("[Estimate] result failed business validation: {Error}", resultValidation.Errors[0].ErrorMessage);
            return Results.Problem(resultValidation.Errors[0].ErrorMessage, statusCode: StatusCodes.Status500InternalServerError);
        }

        CallMetadata enriched = outcome.Metadata with
        {
            DurationMs = stopwatch.ElapsedMilliseconds,
            CostEstimateUsd = pricing.CalculateCost(outcome.Metadata.Provider, outcome.Metadata.InputTokens, outcome.Metadata.OutputTokens)
        };

        if (!enriched.FromCache)
        {
            metrics.RecordLlmCall(enriched.Provider, enriched.Model, enriched.InputTokens, enriched.OutputTokens, enriched.DurationMs);
            metrics.RecordCost(enriched.Provider, enriched.Model, (double)enriched.CostEstimateUsd);

            if (enriched.FinishReason is not null)
            {
                metrics.RecordFinishReason(enriched.Provider, enriched.Model, enriched.FinishReason);
            }
        }

        logger.LogInformation("[Estimate] complete — provider {Provider}, {Phases} phases, {Ms}ms",
            enriched.Provider, outcome.Result.Phases.Count, enriched.DurationMs);

        return Results.Ok(new EstimationResponse(outcome.Result, enriched, llmOptions.Value.PromptVersion));
    }
}
