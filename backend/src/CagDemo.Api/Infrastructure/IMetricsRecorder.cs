namespace CagDemo.Infrastructure;

public interface IMetricsRecorder
{
    void RecordLlmCall(string provider, string model, int inputTokens, int outputTokens, long durationMs);
    void RecordFinishReason(string provider, string model, string reason);
    void RecordCost(string provider, string model, double costUsd);
    void RecordCacheHit();
    void RecordCacheMiss();
    void RecordProviderFailover(string provider);
    void RecordRetry(string provider, int attempt);
    void RecordLlmError(string provider, string errorType);
    void RecordFallbackAttempt(string fromProvider, string toProvider);
    void RecordGuardrailTrigger(string type, string action);
    void RecordContentRetry(string provider, int attempt, string reason);
    void RecordSemanticLookup(double score, bool used);
}
