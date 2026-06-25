namespace CagDemo.Infrastructure.Ai;

public class ResilienceSettings
{
    public string PrimaryProvider { get; init; } = "gemini";
    public string SecondaryProvider { get; init; } = "anthropic";
    public string? TertiaryProvider { get; init; }
    public int MaxRetriesPerProvider { get; init; } = 3;
    public int InitialRetryDelayMs { get; init; } = 1000;

    // Content-level retries (distinct from transport retries above): when the LLM output fails
    // business-coherence validation, re-ask the model with the error appended, up to this many times.
    public int MaxContentRetries { get; init; } = 2;
}
