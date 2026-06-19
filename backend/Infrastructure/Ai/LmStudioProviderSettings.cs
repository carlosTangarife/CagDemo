namespace CagDemo.Infrastructure.Ai;

public class LmStudioProviderSettings
{
    public string Name { get; init; } = string.Empty;
    public string Model { get; init; } = string.Empty;
    public bool Enabled { get; init; }
    public string Endpoint { get; init; } = "http://localhost:1234/v1";
    public int MaxOutputTokens { get; init; } = 4000;
}
