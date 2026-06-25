using System.ComponentModel.DataAnnotations;

namespace CagDemo.Features.Estimation.Domain;

public record Phase(
    [property: Required] string Name,
    [property: Range(1, 52)] int DurationWeeks,
    [property: Range(0, int.MaxValue)] int CostEur,
    [property: Range(0, 100)] int ConfidencePct,
    [property: Required] IReadOnlyList<string> Assumptions
);

public record EstimationResult(
    [property: Required] string Summary,
    // Range starts at 0 (not 1) so a declined outcome (OutOfScope / InsufficientInfo) with zero
    // totals is schema-legal. The "Estimated must be >= 1" rule lives in EstimationResultValidator,
    // conditioned on Status.
    [property: Range(0, int.MaxValue)] int TotalDurationWeeks,
    [property: Range(0, int.MaxValue)] int TotalCostEur,
    [property: Range(0, 100)] int ConfidencePct,
    [property: Required] IReadOnlyList<Phase> Phases
)
{
    /// <summary>
    /// Outcome discriminator. Defaults to <see cref="EstimationStatus.Estimated"/> so existing
    /// callers and older cache entries read as a normal estimate; the prompt-version change that
    /// introduces declines invalidates the cache anyway.
    /// </summary>
    [Required]
    public EstimationStatus Status { get; init; } = EstimationStatus.Estimated;
}
