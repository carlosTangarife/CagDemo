namespace CagDemo.Infrastructure.Ai;

public class ResilienceSettings
{
    public string PrimaryProvider { get; init; } = "gemini";
    public string SecondaryProvider { get; init; } = "anthropic";
    public string? TertiaryProvider { get; init; }
    public int MaxRetriesPerProvider { get; init; } = 3;
    public int InitialRetryDelayMs { get; init; } = 1000;
}
