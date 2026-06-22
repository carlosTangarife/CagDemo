using System.Diagnostics;
using CagDemo.Abstractions;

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
}
