namespace CagDemo.Infrastructure;

public interface IMetricsRecorder
{
    void RecordLlmCall(string provider, string model, int inputTokens, int outputTokens, long durationMs);
    void RecordFinishReason(string provider, string model, string reason);
    void RecordCost(string provider, string model, double costUsd);
    void RecordCacheHit();
    void RecordCacheMiss();
}
