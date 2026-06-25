namespace CagDemo.Infrastructure.Moderation;

/// <summary>
/// Configuration for the input guardrail. <see cref="ShadowMode"/> implements the article's
/// "log first, block later" discipline: when true, a triggered guardrail records a metric and
/// lets the request through instead of returning 400.
/// </summary>
public class ModerationSettings
{
    public const string SectionName = "Moderation";

    /// <summary>Master switch. When false the moderator is a no-op.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Log-only mode — record the trigger but do not block.</summary>
    public bool ShadowMode { get; init; }

    /// <summary>Whether to call the OpenAI Moderation API in addition to the local heuristics.</summary>
    public bool UseOpenAiModeration { get; init; } = true;

    /// <summary>Moderation model id (OpenAI). Defaults to the omni moderation model.</summary>
    public string OpenAiModel { get; init; } = "omni-moderation-latest";
}
