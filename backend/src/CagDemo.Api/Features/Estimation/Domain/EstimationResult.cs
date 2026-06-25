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
    [property: Range(1, int.MaxValue)] int TotalDurationWeeks,
    [property: Range(0, int.MaxValue)] int TotalCostEur,
    [property: Range(0, 100)] int ConfidencePct,
    [property: Required] IReadOnlyList<Phase> Phases
);
