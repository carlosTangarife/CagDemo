using System.Text.Json;
using CagDemo.Abstractions;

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

        await foreach (string chunk in estimation
            .EstimateProjectStreamAsync(meetingSummary, cacheContext)
            .WithCancellation(ct))
        {
            string payload = JsonSerializer.Serialize(new { text = chunk });
            await response.WriteAsync($"data: {payload}\n\n", ct);
            await response.Body.FlushAsync(ct);
        }

        await response.WriteAsync("event: done\ndata: {}\n\n", ct);
        await response.Body.FlushAsync(ct);
    }
}
