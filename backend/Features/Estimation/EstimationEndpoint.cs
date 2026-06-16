using System.Text.Json;
using CagDemo.Abstractions;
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

        try
        {
            int chunkIndex = 0;
            await foreach (string chunk in estimation.EstimateProjectStreamAsync(meetingSummary, cacheContext, ct))
            {
                logger.LogInformation("[SSE] chunk #{Index} at {Time}: {Preview}",
                    ++chunkIndex,
                    DateTime.UtcNow.ToString("HH:mm:ss.fff"),
                    chunk.Length > 40 ? chunk[..40] : chunk);

                string payload = JsonSerializer.Serialize(new { text = chunk });
                await response.WriteAsync($"data: {payload}\n\n", ct);
                await response.BodyWriter.FlushAsync(ct);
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
