namespace CagDemo.Infrastructure.Ai;

public class ProviderSettings
{
    public bool Enabled { get; init; }
    public string ApiKey { get; init; } = string.Empty;
    public string Model { get; init; } = string.Empty;
    public int MaxOutputTokens { get; init; } = 4000;
}
