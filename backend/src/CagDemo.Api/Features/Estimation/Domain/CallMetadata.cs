namespace CagDemo.Features.Estimation.Domain;

public record CallMetadata(
    string Provider,
    string Model,
    int InputTokens,
    int OutputTokens,
    bool FromCache,
    long DurationMs,
    string? FinishReason,
    decimal CostEstimateUsd);
