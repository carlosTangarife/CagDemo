using System.Diagnostics;

namespace CagDemo.Infrastructure;

public class MetricsRecorder : IMetricsRecorder
{
    public void RecordLlmCall(string provider, string model, int inputTokens, int outputTokens, long durationMs)
    {
        TagList tags = new() { { "provider", provider }, { "model", model } };
        Telemetry.LlmInputTokens.Add(inputTokens, tags);
        Telemetry.LlmOutputTokens.Add(outputTokens, tags);
        Telemetry.LlmDurationMs.Record(durationMs, tags);
    }

    public void RecordFinishReason(string provider, string model, string reason)
    {
        TagList tags = new() { { "provider", provider }, { "model", model }, { "reason", reason } };
        Telemetry.LlmFinishReasons.Add(1, tags);
    }

    public void RecordCost(string provider, string model, double costUsd)
    {
        TagList tags = new() { { "provider", provider }, { "model", model } };
        Telemetry.LlmCostUsd.Record(costUsd, tags);
    }

    public void RecordCacheHit() => Telemetry.CacheHits.Add(1);

    public void RecordCacheMiss() => Telemetry.CacheMisses.Add(1);

    public void RecordProviderFailover(string provider)
    {
        Telemetry.ProviderFailovers.Add(1, new TagList { { "provider", provider } });
    }

    public void RecordRetry(string provider, int attempt)
    {
        Telemetry.LlmRetries.Add(1, new TagList { { "provider", provider }, { "attempt", attempt } });
    }

    public void RecordLlmError(string provider, string errorType)
    {
        Telemetry.LlmErrors.Add(1, new TagList { { "provider", provider }, { "error_type", errorType } });
    }

    public void RecordFallbackAttempt(string fromProvider, string toProvider)
    {
        Telemetry.FallbackAttempts.Add(1, new TagList { { "from_provider", fromProvider }, { "to_provider", toProvider } });
    }

    public void RecordGuardrailTrigger(string type, string action)
    {
        Telemetry.GuardrailTriggers.Add(1, new TagList { { "type", type }, { "action", action } });
    }

    public void RecordContentRetry(string provider, int attempt, string reason)
    {
        Telemetry.ContentRetries.Add(1, new TagList { { "provider", provider }, { "attempt", attempt }, { "reason", reason } });
    }

    public void RecordSemanticLookup(double score, bool used)
    {
        // Bucket the score so the metric stays low-cardinality while still supporting calibration.
        string scoreBucket = (Math.Floor(score * 20) / 20).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        Telemetry.SemanticLookups.Add(1, new TagList { { "used", used }, { "score_bucket", scoreBucket } });
    }
}
