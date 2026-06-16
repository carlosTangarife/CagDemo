using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text.Json;
using CagDemo.Abstractions;
using CagDemo.Infrastructure;
using CagDemo.Infrastructure.Resilience;
using Microsoft.Extensions.Logging;

namespace CagDemo.Features.Estimation;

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
        string meetingSummary,
        IEstimationService estimation,
        ICacheService cache,
        HttpResponse response,
        ILogger<EstimationEndpoint> logger,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(meetingSummary))
        {
            response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        string cacheContext = await cache.GetConsolidatedCacheAsync();

        response.ContentType = "text/event-stream";
        response.Headers.CacheControl = "no-cache";
        response.Headers["X-Accel-Buffering"] = "no";
        response.Headers["Connection"] = "keep-alive";

        var stopwatch = Stopwatch.StartNew();
        int chunkIndex = 0;

        try
        {
            await foreach (EstimationUpdate update in estimation.EstimateProjectStreamAsync(meetingSummary, cacheContext, ct))
            {
                if (update.Text is { } text)
                {
                    logger.LogInformation("[SSE] chunk #{Index} at {Time}: {Preview}",
                        ++chunkIndex,
                        DateTime.UtcNow.ToString("HH:mm:ss.fff"),
                        text.Length > 40 ? text[..40] : text);

                    string payload = JsonSerializer.Serialize(new { text });
                    await response.WriteAsync($"data: {payload}\n\n", ct);
                    await response.BodyWriter.FlushAsync(ct);
                }
                else if (update.Metadata is { } meta)
                {
                    CallMetadata enriched = meta with { DurationMs = stopwatch.ElapsedMilliseconds };

                    if (!enriched.FromCache)
                    {
                        TagList tags = new() { { "provider", enriched.Provider }, { "model", enriched.Model } };
                        Telemetry.LlmInputTokens.Add(enriched.InputTokens, tags);
                        Telemetry.LlmOutputTokens.Add(enriched.OutputTokens, tags);
                        Telemetry.LlmDurationMs.Record(enriched.DurationMs, tags);
                    }

                    string metaPayload = JsonSerializer.Serialize(new
                    {
                        provider = enriched.Provider,
                        model = enriched.Model,
                        inputTokens = enriched.InputTokens,
                        outputTokens = enriched.OutputTokens,
                        fromCache = enriched.FromCache,
                        durationMs = enriched.DurationMs
                    });
                    await response.WriteAsync($"event: metadata\ndata: {metaPayload}\n\n", ct);
                    await response.BodyWriter.FlushAsync(ct);
                }
            }

            logger.LogInformation("[SSE] stream complete — {Total} chunks", chunkIndex);
            await response.WriteAsync("event: done\ndata: {}\n\n", ct);
            await response.BodyWriter.FlushAsync(ct);
        }
        catch (ServiceDegradedException ex)
        {
            string errorPayload = JsonSerializer.Serialize(new { error = ex.Message });
            await response.WriteAsync($"event: service-degraded\ndata: {errorPayload}\n\n", ct);
            await response.BodyWriter.FlushAsync(ct);
        }
    }
}
