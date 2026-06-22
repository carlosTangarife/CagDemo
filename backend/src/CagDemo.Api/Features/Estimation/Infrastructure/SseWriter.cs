using CagDemo.Features.Estimation.Domain;

namespace CagDemo.Features.Estimation.Infrastructure;

public class SseWriter(HttpResponse response)
{
    public async Task WriteTextAsync(string text, CancellationToken ct)
    {
        string payload = System.Text.Json.JsonSerializer.Serialize(new { text });
        await response.WriteAsync($"data: {payload}\n\n", ct);
        await response.BodyWriter.FlushAsync(ct);
    }

    public async Task WriteMetadataAsync(CallMetadata metadata, CancellationToken ct)
    {
        string payload = System.Text.Json.JsonSerializer.Serialize(new
        {
            provider = metadata.Provider,
            model = metadata.Model,
            inputTokens = metadata.InputTokens,
            outputTokens = metadata.OutputTokens,
            fromCache = metadata.FromCache,
            durationMs = metadata.DurationMs,
            finishReason = metadata.FinishReason,
            costEstimateUsd = metadata.CostEstimateUsd
        });
        await response.WriteAsync($"event: metadata\ndata: {payload}\n\n", ct);
        await response.BodyWriter.FlushAsync(ct);
    }

    public async Task WriteDoneAsync(CancellationToken ct)
    {
        await response.WriteAsync("event: done\ndata: {}\n\n", ct);
        await response.BodyWriter.FlushAsync(ct);
    }

    public async Task WriteServiceDegradedAsync(string error, CancellationToken ct)
    {
        string payload = System.Text.Json.JsonSerializer.Serialize(new { error });
        await response.WriteAsync($"event: service-degraded\ndata: {payload}\n\n", ct);
        await response.BodyWriter.FlushAsync(ct);
    }
}
