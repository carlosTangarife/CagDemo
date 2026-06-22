using System.Diagnostics;
using CagDemo.Features.Estimation.Domain;
using CagDemo.Features.Estimation.Infrastructure;
using CagDemo.Framework;
using CagDemo.Infrastructure;
using CagDemo.Infrastructure.Cache;
using Microsoft.Extensions.Logging;

namespace CagDemo.Features.Estimation.Presentation;

public class EstimationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/estimate", HandleAsync)
           .WithName("StreamEstimation")
           .WithSummary("Generates a streaming AI-powered software project estimation using CAG")
           .WithTags("Estimation")
           .Produces(200)
           .ProducesProblem(400)
           .ProducesProblem(500);
    }

    private static async Task HandleAsync(
        string description,
        ProjectType projectType,
        DetailLevel detailLevel,
        OutputFormat outputFormat,
        IEstimationService estimation,
        ICacheService cache,
        IMetricsRecorder metrics,
        IPricingService pricing,
        HttpResponse response,
        ILogger<EstimationEndpoint> logger,
        CancellationToken ct)
    {
        description = description?.Trim() ?? string.Empty;

        if (description.Length < EstimationDefaults.MinDescriptionLength)
        {
            response.StatusCode = StatusCodes.Status400BadRequest;
            await response.WriteAsync(
                $$"""{"error":"description must be at least {{EstimationDefaults.MinDescriptionLength}} characters"}""", ct);
            return;
        }

        if (description.Length > EstimationDefaults.MaxDescriptionLength)
        {
            response.StatusCode = StatusCodes.Status400BadRequest;
            await response.WriteAsync(
                $$"""{"error":"description must not exceed {{EstimationDefaults.MaxDescriptionLength}} characters"}""", ct);
            return;
        }

        var request = new EstimationRequest(description, projectType, detailLevel, outputFormat);
        string cacheContext = await cache.GetConsolidatedCacheAsync();

        response.ContentType = "text/event-stream";
        response.Headers.CacheControl = "no-cache";
        response.Headers["X-Accel-Buffering"] = "no";
        response.Headers["Connection"] = "keep-alive";

        var sse = new SseWriter(response);
        var stopwatch = Stopwatch.StartNew();
        int chunkIndex = 0;

        try
        {
            await foreach (EstimationUpdate update in estimation.EstimateProjectStreamAsync(request, cacheContext, ct))
            {
                switch (update)
                {
                    case { Text: { } text }:
                        ++chunkIndex;
                        await sse.WriteTextAsync(text, ct);
                        break;

                    case { Metadata: { } meta }:
                        CallMetadata enriched = meta with
                        {
                            DurationMs = stopwatch.ElapsedMilliseconds,
                            CostEstimateUsd = pricing.CalculateCost(meta.Provider, meta.InputTokens, meta.OutputTokens)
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

                        await sse.WriteMetadataAsync(enriched, ct);
                        break;
                }
            }

            logger.LogInformation("[SSE] stream complete — {Total} chunks", chunkIndex);
            await sse.WriteDoneAsync(ct);
        }
        catch (Domain.ServiceDegradedException ex)
        {
            await sse.WriteServiceDegradedAsync(ex.Message, ct);
        }
    }
}
