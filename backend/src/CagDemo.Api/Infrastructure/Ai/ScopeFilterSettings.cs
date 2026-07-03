namespace CagDemo.Infrastructure.Ai;

/// <summary>
/// Configuration for the low-confidence output filter (<see cref="Features.Estimation.Application.ScopeResponseFilter"/>).
/// A <b>filter</b>-policy guardrail: never errors, it re-classifies a low-confidence estimate as a
/// graceful <c>InsufficientInfo</c> decline.
/// </summary>
public class ScopeFilterSettings
{
    public const string SectionName = "ScopeFilter";

    /// <summary>Master switch. When false the filter is a pass-through.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>An `Estimated` result below this confidence (%) is converted to `InsufficientInfo`.</summary>
    public int LowConfidenceThreshold { get; init; } = 30;
}
