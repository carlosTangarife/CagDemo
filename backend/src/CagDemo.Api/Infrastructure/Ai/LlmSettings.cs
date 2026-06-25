namespace CagDemo.Infrastructure.Ai;

public class LlmSettings
{
    public const string SectionName = "Llm";
    public ProviderSettings Gemini { get; init; } = new();
    public ProviderSettings Anthropic { get; init; } = new();
    public ProviderSettings OpenAI { get; init; } = new();
    public LmStudioProviderSettings[] LmStudio { get; init; } = [];
    public ResilienceSettings Resilience { get; init; } = new();
    public string PromptVersion { get; init; } = "v2";
}
