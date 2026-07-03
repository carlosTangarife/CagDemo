namespace CagDemo.Features.Estimation.Domain;

/// <summary>
/// Which cache (if any) served the result. <see cref="CallMetadata.FromCache"/> is retained for
/// backward compatibility and is consistent with <c>CacheKind != None</c>.
/// </summary>
public enum CacheKind
{
    None,
    Exact,
    Semantic
}

public record CallMetadata(
    string Provider,
    string Model,
    int InputTokens,
    int OutputTokens,
    bool FromCache,
    long DurationMs,
    string? FinishReason,
    decimal CostEstimateUsd,
    CacheKind CacheKind = CacheKind.None,
    double? SimilarityScore = null);
