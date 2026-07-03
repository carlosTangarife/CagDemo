using CagDemo.Features.Estimation.Application;
using CagDemo.Features.Estimation.Domain;
using Xunit;

namespace CagDemo.Tests.Features.Estimation;

public class ScopeResponseFilterTests
{
    private static EstimationResult Estimated(int confidence) => new(
        Summary: "A confident-looking estimate",
        TotalDurationWeeks: 10,
        TotalCostEur: 12_000,
        ConfidencePct: confidence,
        Phases: [new Phase("Build", 10, 12_000, confidence, ["a"])])
    { Status = EstimationStatus.Estimated };

    private static ScopeResponseFilter Filter(int threshold = 30, bool enabled = true) =>
        new(lowConfidenceThreshold: threshold, enabled: enabled);

    [Fact]
    public void LowConfidenceEstimated_IsConvertedToInsufficientInfo()
    {
        EstimationResult result = Filter().Apply(Estimated(confidence: 20));

        Assert.Equal(EstimationStatus.InsufficientInfo, result.Status);
        Assert.Empty(result.Phases);
        Assert.Equal(0, result.TotalDurationWeeks);
        Assert.Equal(0, result.TotalCostEur);
        Assert.False(string.IsNullOrWhiteSpace(result.Summary));
    }

    [Fact]
    public void HighConfidenceEstimated_PassesThroughUnchanged()
    {
        EstimationResult input = Estimated(confidence: 80);
        EstimationResult result = Filter().Apply(input);

        Assert.Equal(EstimationStatus.Estimated, result.Status);
        Assert.NotEmpty(result.Phases);
        Assert.Equal(12_000, result.TotalCostEur);
    }

    [Fact]
    public void AtThreshold_StaysEstimated()
    {
        // Policy is `< threshold`, so exactly 30 is still an estimate (matches the reference).
        EstimationResult result = Filter(threshold: 30).Apply(Estimated(confidence: 30));

        Assert.Equal(EstimationStatus.Estimated, result.Status);
    }

    [Fact]
    public void AlreadyDeclined_IsNotTouched()
    {
        var declined = new EstimationResult(
            Summary: "Out of scope: not software", TotalDurationWeeks: 0, TotalCostEur: 0,
            ConfidencePct: 0, Phases: [])
        { Status = EstimationStatus.OutOfScope };

        EstimationResult result = Filter().Apply(declined);

        Assert.Equal(EstimationStatus.OutOfScope, result.Status);
        Assert.Equal("Out of scope: not software", result.Summary);
    }

    [Fact]
    public void Disabled_PassesEverythingThrough()
    {
        EstimationResult result = Filter(enabled: false).Apply(Estimated(confidence: 5));

        Assert.Equal(EstimationStatus.Estimated, result.Status);
        Assert.NotEmpty(result.Phases);
    }
}
